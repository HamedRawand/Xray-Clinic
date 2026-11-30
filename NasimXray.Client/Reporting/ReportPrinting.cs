using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuestPDF.Fluent;
using Serilog;

namespace NasimXray.Client.Reporting;

// Turns the edited report into real A4 pages. The same paginator drives the print preview, the printer and the PDF
// export, so what is printed is what the preview shows: letterhead and patient block at the top of page 1, a one-line
// running header on the next pages, and "Page X of Y" in the footer of every page, inside the margins.
public sealed class ReportPaginator : DocumentPaginator
{
    private readonly DocumentPaginator _inner;
    private readonly ReportInfo _info;
    private readonly ReportLayout _layout;
    private readonly ImageSource? _background;

    // background: the clinic's letterhead picture, drawn behind each page for the preview and the PDF only (pass null to print).
    public ReportPaginator(FlowDocument body, ReportInfo info, ReportLayout layout, bool blackAndWhite, ImageSource? background = null)
    {
        _info = info;
        _layout = layout;
        _background = background;

        if (blackAndWhite) ReportPrinting.MakeMonochrome(body);

        // The editor's text box shows unaligned paragraphs left-aligned, but a free-standing FlowDocument justifies them:
        // without this the printout would stretch lines the radiologist saw as ragged (worst before a picture).
        body.TextAlignment = TextAlignment.Left;
        body.PageWidth = layout.PageWidth;
        body.PageHeight = layout.PageHeight;
        body.PagePadding = new Thickness(layout.MarginLeft, layout.MarginTop, layout.MarginRight, layout.MarginBottom);
        body.ColumnWidth = layout.ContentWidth; // one column
        body.ColumnGap = 0;
        body.IsColumnWidthFlexible = false;

        // The generated top of the report is part of the flow, exactly as on the editor's sheet.
        var header = new BlockUIContainer(ReportHeader.BuildFirstPage(info, layout.ContentWidth, layout.PrePrinted));
        if (body.Blocks.FirstBlock is { } first) body.Blocks.InsertBefore(first, header);
        else body.Blocks.Add(header);

        _inner = ((IDocumentPaginatorSource)body).DocumentPaginator;
        _inner.PageSize = new Size(layout.PageWidth, layout.PageHeight);
        _inner.ComputePageCount();
    }

    public override bool IsPageCountValid => _inner.IsPageCountValid;
    public override int PageCount => _inner.PageCount;
    public override Size PageSize { get => _inner.PageSize; set => _inner.PageSize = value; }
    public override IDocumentPaginatorSource? Source => _inner.Source;

    public override DocumentPage GetPage(int pageNumber)
    {
        var page = _inner.GetPage(pageNumber);
        var size = page.Size;

        var chrome = new Canvas { Width = size.Width, Height = size.Height };
        var width = _layout.ContentWidth;

        if (_layout.PrePrinted)
        {
            // The paper carries the letterhead and footer: print only the page number (and the patient after page 1),
            // just above the body, inside the top margin.
            var strip = ReportHeader.BuildPrePrintedStrip(_info, width, pageNumber + 1, PageCount);
            if (strip is not null)
            {
                strip.Measure(new Size(width, double.PositiveInfinity));
                Canvas.SetLeft(strip, _layout.MarginLeft);
                Canvas.SetTop(strip, Math.Max(4, _layout.MarginTop - strip.DesiredSize.Height - 8));
                chrome.Children.Add(strip);
            }
        }
        else
        {
            if (pageNumber > 0)
            {
                var running = ReportHeader.BuildRunningHeader(_info, width);
                running.Measure(new Size(width, double.PositiveInfinity));
                Canvas.SetLeft(running, _layout.MarginLeft);
                Canvas.SetTop(running, Math.Max(4, _layout.MarginTop - running.DesiredSize.Height - 8));
                chrome.Children.Add(running);
            }

            var footer = ReportHeader.BuildFooter(_info, width, pageNumber + 1, PageCount);
            footer.Measure(new Size(width, double.PositiveInfinity));
            Canvas.SetLeft(footer, _layout.MarginLeft);
            Canvas.SetTop(footer, size.Height - _layout.MarginBottom + 8);
            chrome.Children.Add(footer);
        }

        chrome.Measure(size);
        chrome.Arrange(new Rect(size));

        var container = new ContainerVisual();
        if (_background is not null)
        {
            var backdrop = new DrawingVisual();
            using (var dc = backdrop.RenderOpen())
                dc.DrawImage(_background, new Rect(0, 0, size.Width, size.Height));
            container.Children.Add(backdrop);
        }
        container.Children.Add(page.Visual);
        container.Children.Add(chrome);
        return new DocumentPage(container, size, page.BleedBox, page.ContentBox);
    }
}
public static class ReportPrinting
{
    // How many A4 pages the report currently needs (shown under the sheet).
    public static int CountPages(ReportEditorControl editor)
    {
        if (editor.Info is null) return 1;
        try
        {
            var paginator = new ReportPaginator(editor.CloneDocument(), editor.Info, editor.EffectiveLayout, blackAndWhite: false);
            return Math.Max(1, paginator.PageCount);
        }
        catch (Exception ex)
        {
            Log.Debug(ex, "Could not count the report's pages");
            return 1;
        }
    }

    // Prints on the printer the user picks in the standard dialog. Returns false if they cancelled.
    public static bool Print(Window? owner, ReportPaginator paginator, ReportLayout layout, bool blackAndWhite, string title)
    {
        var dialog = new PrintDialog { UserPageRangeEnabled = true, MinPage = 1, MaxPage = (uint)Math.Max(1, paginator.PageCount) };
        if (dialog.ShowDialog() != true) return false;

        try
        {
            var ticket = dialog.PrintTicket;
            ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4);
            ticket.PageOrientation = layout.IsLandscape ? PageOrientation.Landscape : PageOrientation.Portrait;
            if (blackAndWhite && dialog.PrintQueue.GetPrintCapabilities().OutputColorCapability.Contains(OutputColor.Monochrome))
                ticket.OutputColor = OutputColor.Monochrome;
            dialog.PrintTicket = dialog.PrintQueue.MergeAndValidatePrintTicket(dialog.PrintQueue.UserPrintTicket, ticket).ValidatedPrintTicket;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not apply the A4/orientation settings to the print ticket; printing with the printer's own");
        }

        dialog.PrintDocument(paginator, title);
        return true;
    }

    // Writes the pages as images in an A4 PDF, so it looks exactly like the preview on any PDF reader.
    // (The text in the PDF is not selectable: each page is a picture of the printed page.)
    public static void ExportPdf(ReportPaginator paginator, ReportLayout layout, string path, bool blackAndWhite)
    {
        const double dpi = 200;
        var pages = new List<byte[]>();
        for (var i = 0; i < paginator.PageCount; i++)
        {
            var page = paginator.GetPage(i);
            var pixelWidth = (int)Math.Ceiling(page.Size.Width * dpi / 96.0);
            var pixelHeight = (int)Math.Ceiling(page.Size.Height * dpi / 96.0);

            var paper = new DrawingVisual();
            using (var dc = paper.RenderOpen())
                dc.DrawRectangle(Brushes.White, null, new Rect(page.Size));

            var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(paper);
            bitmap.Render(page.Visual);

            BitmapSource final = bitmap;
            if (blackAndWhite) final = new FormatConvertedBitmap(bitmap, PixelFormats.Gray8, null, 0);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(final));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            pages.Add(stream.ToArray());
            page.Dispose();
        }

        var widthPoints = (float)(layout.PageWidth * 0.75);
        var heightPoints = (float)(layout.PageHeight * 0.75);
        Document.Create(container =>
        {
            foreach (var png in pages)
                container.Page(p =>
                {
                    p.Size(widthPoints, heightPoints, QuestPDF.Infrastructure.Unit.Point);
                    p.Margin(0);
                    p.Content().Image(png).FitArea();
                });
        }).GeneratePdf(path);
    }

    // Greys for a monochrome printer: coloured text becomes dark grey and highlights / shading become light grey, so
    // nothing turns into a dark block that hides the words on it.
    public static void MakeMonochrome(FlowDocument doc)
    {
        foreach (var element in Elements(doc))
        {
            if (element is not TextElement text) continue;

            if (text.ReadLocalValue(TextElement.ForegroundProperty) is SolidColorBrush fg)
            {
                var lum = Luminance(fg.Color);
                var value = (byte)Math.Min(lum * 0.55, 0x50);
                text.Foreground = new SolidColorBrush(Color.FromRgb(value, value, value));
            }

            if (text.ReadLocalValue(TextElement.BackgroundProperty) is SolidColorBrush bg && bg.Color.A > 0)
            {
                var lum = Luminance(bg.Color);
                var value = (byte)(255 - (255 - lum) * 0.55);
                text.Background = new SolidColorBrush(Color.FromRgb(value, value, value));
            }

            if (text is TableCell cell && cell.ReadLocalValue(TableCell.BorderBrushProperty) is SolidColorBrush border && border.Color.A > 0)
                cell.BorderBrush = Brushes.Black;
        }
    }

    private static double Luminance(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

    private static IEnumerable<DependencyObject> Elements(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject d) continue;
            yield return d;
            foreach (var inner in Elements(d)) yield return inner;
        }
    }
}
