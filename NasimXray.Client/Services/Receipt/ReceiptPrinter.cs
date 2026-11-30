using System.Printing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using NasimXray.Client.Helpers;
using NasimXray.Shared.Dtos.Billing;
using Serilog;

namespace NasimXray.Client.Services.Receipt;

public enum ReceiptPrintFailure { NoPrinter, PrinterMissing, PrintFailed }

public sealed class ReceiptPrintException : Exception
{
    public ReceiptPrintFailure Reason { get; }

    public ReceiptPrintException(ReceiptPrintFailure reason, string message, Exception? inner = null) : base(message, inner) =>
        Reason = reason;
}

// What actually happened, for the things that can go wrong without the receipt itself being lost.
// PaperWidthIgnored: the driver offers no page of the chosen width, so the receipt went out on the driver's own page size.
public sealed record ReceiptPrintResult(bool CutCommandFailed, bool PaperWidthIgnored);

// Sends a receipt straight to the chosen printer on a custom page exactly as wide as the paper roll and as long as the
// receipt, so nothing is printed through an A4 template and no blank paper follows the last line.
public static class ReceiptPrinter
{
    private const double MinPageHeightMm = 20;

    public static IReadOnlyList<string> GetPrinterNames()
    {
        try
        {
            using var server = new PrintServer();
            return server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections })
                .Select(q => q.FullName)
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not list the installed printers");
            return Array.Empty<string>();
        }
    }

    public static ReceiptPrintResult PrintReceipt(InvoiceDto invoice, ReceiptPrintSettings settings) =>
        PrintBlocks($"Receipt {invoice.Id}", settings, (s, width, isDari) => ReceiptBuilder.Build(invoice, s, width, isDari));

    // A referring physician's details on the same roll, with the same printer, paper width, margins and font as the receipts.
    public static ReceiptPrintResult PrintPhysician(NasimXray.Shared.Dtos.ReferringPhysicians.ReferringPhysicianDto physician, ReceiptPrintSettings settings) =>
        PrintBlocks(physician.Name, settings, (s, width, isDari) => ReceiptBuilder.BuildPhysician(physician, s, width, isDari));

    public static ReceiptPrintResult PrintTest(ReceiptPrintSettings settings)
    {
        var isDari = AppSession.Language == AppLanguage.Dari;
        var note = $"{settings.PrinterName}\n{settings.PaperWidthMm} mm paper, margins {settings.MarginMm:0.#} mm";
        var sample = ReceiptBuilder.SampleInvoice(isDari);
        return PrintBlocks($"Receipt {sample.Id}", settings, (s, width, dari) => ReceiptBuilder.Build(sample, s, width, dari, note));
    }

    // build: makes the blocks to print for a given content width (and language); used to measure and to paginate.
    private static ReceiptPrintResult PrintBlocks(string jobTitle, ReceiptPrintSettings settings, Func<ReceiptPrintSettings, double, bool, List<FrameworkElement>> build)
    {
        settings = settings.Clone();
        settings.Normalize();

        if (string.IsNullOrWhiteSpace(settings.PrinterName))
            throw new ReceiptPrintException(ReceiptPrintFailure.NoPrinter, "No receipt printer has been chosen.");

        var isDari = AppSession.Language == AppLanguage.Dari;
        var cutFailed = false;
        var paperWidthIgnored = false;

        try
        {
            using var queue = FindQueue(settings.PrinterName)
                ?? throw new ReceiptPrintException(ReceiptPrintFailure.PrinterMissing, $"Printer '{settings.PrinterName}' is not installed on this PC.");

            var layout = PlanLayout(queue, settings, isDari, build);
            paperWidthIgnored = !layout.PaperWidthHonoured;
            if (paperWidthIgnored)
                Log.Warning("Printer {Printer} did not accept a {Width} mm receipt page; printing on its own page size {Page}",
                    settings.PrinterName, settings.PaperWidthMm, layout.PageSize);

            for (var copy = 0; copy < settings.Copies; copy++)
            {
                var paginator = new ReceiptPaginator(layout, () => build(settings, layout.ContentWidth, isDari));
                var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = layout.Ticket };
                dialog.PrintDocument(paginator, jobTitle);

                // A separate raw job: most receipt printers cut when they receive it. Not every driver accepts raw jobs.
                if (settings.AutoCut && !RawPrinter.TrySendCut(queue.FullName))
                    cutFailed = true;
            }
        }
        catch (ReceiptPrintException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Receipt printing failed");
            throw new ReceiptPrintException(ReceiptPrintFailure.PrintFailed, ex.Message, ex);
        }

        return new ReceiptPrintResult(cutFailed, paperWidthIgnored);
    }

    private static PrintQueue? FindQueue(string name)
    {
        using var server = new PrintServer();
        foreach (var queue in server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }))
        {
            if (string.Equals(queue.FullName, name, StringComparison.OrdinalIgnoreCase))
                return queue;
            queue.Dispose();
        }
        return null;
    }

    // Works out the page: the width of the roll, the length of this receipt, and the area the printer can really reach
    // (thermal printers cannot print under the paper guides, so an 80 mm roll is often 72 mm wide in practice).
    private static Layout PlanLayout(PrintQueue queue, ReceiptPrintSettings settings, bool isDari, Func<ReceiptPrintSettings, double, bool, List<FrameworkElement>> build)
    {
        var paperWidth = ReceiptBuilder.MmToDip(settings.PaperWidthMm);
        var margin = ReceiptBuilder.MmToDip(settings.MarginMm);
        var minHeight = ReceiptBuilder.MmToDip(MinPageHeightMm);

        // First pass: a generously tall page, only to learn the printable width.
        var probe = Validate(queue, new PageMediaSize(paperWidth, ReceiptBuilder.MmToDip(500)));
        var left = margin;
        var right = paperWidth - margin;
        if (probe.Capabilities?.PageImageableArea is { } area)
        {
            left = Math.Max(left, area.OriginWidth);
            right = Math.Min(right, area.OriginWidth + area.ExtentWidth);
        }
        var contentWidth = Math.Max(ReceiptBuilder.MmToDip(20), right - left);

        // Second pass: measure the receipt at that width and ask for a page exactly that long.
        var heights = MeasureBlocks(build(settings, contentWidth, isDari), contentWidth);
        var top = margin;
        var bottom = margin;
        var needed = Math.Max(minHeight, Math.Ceiling(top + heights.Sum() + bottom));

        var final = Validate(queue, new PageMediaSize(paperWidth, needed));

        // Not every driver accepts a custom page (office printers and "print to PDF" fall back to Letter or A4). If this
        // one lists a roll of the right width among its own sizes, use that; otherwise print on what it gives us and
        // report it, because the receipt will then not be paper-sized.
        var widthHonoured = IsWidth(final.Ticket, paperWidth);
        if (!widthHonoured && final.Capabilities?.PageMediaSizeCapability is { } sizes)
        {
            var candidates = sizes.Where(s => s.Width is { } w && s.Height is not null && Math.Abs(w - paperWidth) <= ReceiptBuilder.MmToDip(3)).ToList();
            var pick = candidates.Where(s => s.Height >= needed).OrderBy(s => s.Height).FirstOrDefault()
                ?? candidates.OrderByDescending(s => s.Height).FirstOrDefault();
            if (pick is not null)
            {
                var retry = Validate(queue, pick.PageMediaSizeName is { } name && name != PageMediaSizeName.Unknown
                    ? new PageMediaSize(name) : new PageMediaSize(pick.Width!.Value, pick.Height!.Value));
                if (IsWidth(retry.Ticket, paperWidth))
                {
                    final = retry;
                    widthHonoured = true;
                }
            }
        }

        var pageWidth = final.Ticket.PageMediaSize?.Width ?? paperWidth;
        var pageHeight = final.Ticket.PageMediaSize?.Height ?? needed;

        // The driver may insist on a shorter page than asked for: then the receipt simply continues on the next page.
        var pages = SplitIntoPages(heights, Math.Max(pageHeight, minHeight) - top - bottom);
        if (pages.Count == 1 && pageHeight < needed) pageHeight = needed;

        return new Layout(final.Ticket, new Size(pageWidth, pageHeight), left, top, contentWidth, pages, widthHonoured);
    }

    private static bool IsWidth(PrintTicket ticket, double width) =>
        ticket.PageMediaSize?.Width is { } w && Math.Abs(w - width) <= ReceiptBuilder.MmToDip(3);

    private static (PrintTicket Ticket, PrintCapabilities? Capabilities) Validate(PrintQueue queue, PageMediaSize size)
    {
        PrintTicket baseTicket;
        try { baseTicket = queue.UserPrintTicket ?? queue.DefaultPrintTicket; }
        catch { baseTicket = queue.DefaultPrintTicket; }

        var wanted = new PrintTicket
        {
            PageMediaSize = size,
            PageOrientation = PageOrientation.Portrait,
            OutputColor = OutputColor.Monochrome,
            CopyCount = 1,
        };

        var ticket = queue.MergeAndValidatePrintTicket(baseTicket, wanted).ValidatedPrintTicket;
        PrintCapabilities? capabilities = null;
        try { capabilities = queue.GetPrintCapabilities(ticket); }
        catch (Exception ex) { Log.Debug(ex, "Printer capabilities unavailable"); }
        return (ticket, capabilities);
    }

    private static List<double> MeasureBlocks(List<FrameworkElement> blocks, double width)
    {
        var heights = new List<double>(blocks.Count);
        foreach (var block in blocks)
        {
            block.Measure(new Size(width, double.PositiveInfinity));
            heights.Add(block.DesiredSize.Height);
        }
        return heights;
    }

    // Whole blocks per page; a block taller than a page still gets a page of its own.
    private static List<(int Start, int Count)> SplitIntoPages(List<double> heights, double pageContentHeight)
    {
        var pages = new List<(int, int)>();
        var start = 0;
        var used = 0.0;
        for (var i = 0; i < heights.Count; i++)
        {
            if (i > start && used + heights[i] > pageContentHeight)
            {
                pages.Add((start, i - start));
                start = i;
                used = 0;
            }
            used += heights[i];
        }
        pages.Add((start, heights.Count - start));
        return pages;
    }

    private sealed record Layout(PrintTicket Ticket, Size PageSize, double Left, double Top, double ContentWidth,
        List<(int Start, int Count)> Pages, bool PaperWidthHonoured);

    private sealed class ReceiptPaginator : DocumentPaginator
    {
        private readonly Layout _layout;
        private readonly Func<List<FrameworkElement>> _build;

        public ReceiptPaginator(Layout layout, Func<List<FrameworkElement>> build)
        {
            _layout = layout;
            _build = build;
        }

        public override bool IsPageCountValid => true;
        public override int PageCount => _layout.Pages.Count;
        public override Size PageSize { get => _layout.PageSize; set { } }
        public override IDocumentPaginatorSource? Source => null;

        public override DocumentPage GetPage(int pageNumber)
        {
            // Fresh blocks for every page: a WPF element can only be in one visual tree at a time.
            var blocks = _build();
            var (start, count) = _layout.Pages[pageNumber];

            var panel = new StackPanel { Width = _layout.ContentWidth };
            for (var i = start; i < start + count && i < blocks.Count; i++)
                panel.Children.Add(blocks[i]);

            var host = new Canvas { Width = _layout.PageSize.Width, Height = _layout.PageSize.Height };
            Canvas.SetLeft(panel, _layout.Left);
            Canvas.SetTop(panel, _layout.Top);
            host.Children.Add(panel);

            host.Measure(_layout.PageSize);
            host.Arrange(new Rect(_layout.PageSize));
            host.UpdateLayout();

            var full = new Rect(_layout.PageSize);
            return new DocumentPage(host, _layout.PageSize, full, full);
        }
    }

    // ESC/POS "feed to the cutting position and cut" sent as a raw print job.
    private static class RawPrinter
    {
        private static readonly byte[] CutCommand = { 0x1D, 0x56, 0x42, 0x00 };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DocInfo
        {
            public string DocName;
            public string? OutputFile;
            public string DataType;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool OpenPrinter(string printerName, out IntPtr handle, IntPtr defaults);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int StartDocPrinter(IntPtr handle, int level, ref DocInfo info);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool StartPagePrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool WritePrinter(IntPtr handle, byte[] buffer, int count, out int written);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndPagePrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndDocPrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr handle);

        public static bool TrySendCut(string printerName)
        {
            if (!OpenPrinter(printerName, out var handle, IntPtr.Zero))
            {
                Log.Warning("Cut command: could not open printer {Printer} (error {Error})", printerName, Marshal.GetLastWin32Error());
                return false;
            }

            try
            {
                var info = new DocInfo { DocName = "Receipt cut", OutputFile = null, DataType = "RAW" };
                if (StartDocPrinter(handle, 1, ref info) == 0)
                {
                    Log.Warning("Cut command: printer {Printer} refused a raw job (error {Error})", printerName, Marshal.GetLastWin32Error());
                    return false;
                }

                try
                {
                    StartPagePrinter(handle);
                    var ok = WritePrinter(handle, CutCommand, CutCommand.Length, out _);
                    EndPagePrinter(handle);
                    return ok;
                }
                finally
                {
                    EndDocPrinter(handle);
                }
            }
            finally
            {
                ClosePrinter(handle);
            }
        }
    }
}
