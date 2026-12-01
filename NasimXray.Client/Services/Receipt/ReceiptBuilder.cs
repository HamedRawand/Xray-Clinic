using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using NasimXray.Client.Helpers;
using NasimXray.Shared;
using NasimXray.Shared.Dtos.Billing;
using NasimXray.Shared.Enums;

namespace NasimXray.Client.Services.Receipt;

// Lays a payment receipt out for a thermal paper roll as a list of WPF "blocks" (header, patient, items, totals ...).
// The settings preview shows the blocks as they are; the printer measures them for the exact paper length and
// moves whole blocks onto the next page only if the driver cannot give a long enough page. Black on white only.
public static class ReceiptBuilder
{
    private const string FontName = "Segoe UI";

    public static double MmToDip(double mm) => mm / 25.4 * 96.0;

    public static string DefaultThanks(bool isDari) =>
        isDari ? "از اعتماد شما سپاسگزاریم. صحت و سلامتی برای شما آرزو می‌کنیم."
               : "Thank you for choosing us. We wish you good health.";

    // testNote: extra lines printed above the receipt on a test page (printer name, paper width) plus a width ruler.
    // colorLogo: for a normal (paper) printer the clinic logo keeps its colours instead of being reduced to black and white for the roll.
    public static List<FrameworkElement> Build(InvoiceDto invoice, ReceiptPrintSettings settings, double contentWidth,
        bool isDari, string? testNote = null, bool colorLogo = false)
    {
        var c = new Context(settings, contentWidth, isDari) { ColorLogo = colorLogo };
        var blocks = new List<FrameworkElement>();

        if (testNote is not null)
        {
            blocks.Add(c.Text("*** TEST PRINT ***", 1.15, bold: true, TextAlignment.Center, forceLtr: true));
            blocks.Add(c.Text(testNote, 0.9, bold: false, TextAlignment.Center, forceLtr: true));
            blocks.Add(c.Ruler());
            blocks.Add(c.Dashes());
        }

        AddHeader(blocks, c);
        blocks.Add(c.Dashes());
        AddReceiptInfo(blocks, c, invoice);
        blocks.Add(c.Dashes());
        AddItems(blocks, c, invoice);
        AddTotals(blocks, c, invoice);
        AddPayments(blocks, c, invoice);
        AddFooter(blocks, c, settings);

        // A little paper below the last line so the cutter does not slice through it.
        blocks.Add(new Border { Height = MmToDip(3) });
        return blocks;
    }

    // A referring physician's details for the thermal roll: the clinic heading, the doctor's name, then clinic / phone / address
    // (empty fields are left out) and the print date. Uses the same settings as a receipt (font, spacing, alignment, width).
    public static List<FrameworkElement> BuildPhysician(NasimXray.Shared.Dtos.ReferringPhysicians.ReferringPhysicianDto physician,
        ReceiptPrintSettings settings, double contentWidth, bool isDari)
    {
        var c = new Context(settings, contentWidth, isDari);
        var blocks = new List<FrameworkElement>();

        AddHeader(blocks, c);
        blocks.Add(c.Dashes());
        blocks.Add(c.Text(c.L("REFERRING PHYSICIAN", "داکتر رجعت‌دهنده"), 0.9, bold: false, TextAlignment.Center));
        blocks.Add(c.Text(physician.Name, 1.35, bold: true, TextAlignment.Center));
        blocks.Add(c.Dashes());

        void Field(string label, string? value, bool ltr)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            blocks.Add(c.Text(label, 0.8, bold: false, c.Start));
            // Phone numbers read left to right but still start at the paper's own edge (the right edge in Dari).
            blocks.Add(c.Text(value.Trim(), 1.05, bold: true, ltr && isDari ? TextAlignment.Right : c.Start, forceLtr: ltr));
        }
        Field(c.L("Clinic", "کلینیک"), physician.ClinicName, ltr: false);
        Field(c.L("Phone", "تلفون"), physician.PhoneNumber, ltr: true);
        Field(c.L("Address", "آدرس"), physician.Address, ltr: false);

        blocks.Add(c.Dashes());
        blocks.Add(c.Text($"{c.L("Printed on", "تاریخ چاپ")}: {CalendarFormat.Format(DateTime.Now, "date")}", 0.85, bold: false, TextAlignment.Center));

        // A little paper below the last line so the cutter does not slice through it.
        blocks.Add(new Border { Height = MmToDip(3) });
        return blocks;
    }

    // A stand-in invoice for the preview and the test print.
    public static InvoiceDto SampleInvoice(bool isDari)
    {
        var now = DateTime.Now;
        return new InvoiceDto
        {
            Id = 1042,
            PatientName = isDari ? "احمد کریمی" : "Ahmad Karimi",
            PatientCode = "P-000128",
            CreatedAt = now,
            Total = 3300m,
            AmountPaid = 2000m,
            Balance = 1300m,
            Lines =
            {
                new InvoiceLineDto { ExamNumber = "X-2301", ExamTypeName = isDari ? "رادیوگرافی قفسه سینه" : "Chest X-ray", ListPrice = 1500m, Price = 1500m },
                new InvoiceLineDto { ExamNumber = "U-0417", ExamTypeName = isDari ? "سونوگرافی بطن" : "Abdominal ultrasound", ListPrice = 2000m,
                    DiscountAmount = 200m, DiscountReason = isDari ? "مریض فقیر" : "Needy patient", Price = 1800m },
            },
            Payments =
            {
                new PaymentDto { Amount = 2000m, Method = PaymentMethod.Cash, Timestamp = now },
            },
        };
    }

    // ---- sections -------------------------------------------------------------------------------------------------

    private static void AddHeader(List<FrameworkElement> blocks, Context c)
    {
        var profile = ClinicInfoService.Profile;
        var align = c.Align(c.Settings.HeaderAlignment);

        if (c.Settings.ShowLogo && c.ColorLogo && ClinicInfoService.Logo is { } colorLogo)
        {
            blocks.Add(new Image
            {
                Source = colorLogo,
                // A logo that already shows the clinic's name is drawn larger (and the name is not typed again below).
                MaxHeight = ClinicInfoService.LogoReplacesName ? 100 : 56, MaxWidth = ClinicInfoService.LogoReplacesName ? 340 : 160,
                HorizontalAlignment = c.HAlign(c.Settings.HeaderAlignment),
                Margin = new Thickness(0, 0, 0, c.Gap),
            });
        }
        else if (c.Settings.ShowLogo && ClinicInfoService.LogoBytes is { Length: > 0 } logoBytes
            && c.MonochromeLogo(logoBytes) is { } logo)
        {
            blocks.Add(new Image
            {
                Source = logo,
                Width = logo.Width, // already sized in device-independent units by MonochromeLogo
                Height = logo.Height,
                HorizontalAlignment = c.HAlign(c.Settings.HeaderAlignment),
                Margin = new Thickness(0, 0, 0, c.Gap),
            });
        }

        // The name in the active language is the headline; the other language (if the clinic entered one) sits under it.
        var english = profile?.NameEnglish;
        var dari = profile?.NameDari;
        if (string.IsNullOrWhiteSpace(english) && string.IsNullOrWhiteSpace(dari)) english = ClinicInfoService.Title;
        var first = c.IsDari ? dari : english;
        var second = c.IsDari ? english : dari;
        if (string.IsNullOrWhiteSpace(first)) { first = second; second = null; }

        if (!(c.ColorLogo && ClinicInfoService.LogoReplacesName))
        {
            blocks.Add(c.Text(first!, 1.35, bold: true, align, brush: c.Heading));
            if (!string.IsNullOrWhiteSpace(second)) blocks.Add(c.Text(second!, 1.05, bold: true, align, brush: c.Heading));
        }
        if (!string.IsNullOrWhiteSpace(profile?.Tagline)) blocks.Add(c.Text(profile!.Tagline, 0.85, bold: false, align));
        foreach (var line in new[] { profile?.Address, profile?.Phone, profile?.Email })
            if (!string.IsNullOrWhiteSpace(line)) blocks.Add(c.Text(line!, 0.85, bold: false, align, forceLtr: line == profile?.Phone || line == profile?.Email));
    }

    private static void AddReceiptInfo(List<FrameworkElement> blocks, Context c, InvoiceDto invoice)
    {
        blocks.Add(c.Text(c.L("PAYMENT RECEIPT", "رسید پرداخت"), 1.1, bold: true, TextAlignment.Center));
        blocks.Add(c.Row(c.L("Receipt No.", "شماره رسید"), invoice.Id.ToString(CultureInfo.InvariantCulture), bold: true));
        blocks.Add(c.Row(c.L("Date", "تاریخ"), CalendarFormat.Format(invoice.CreatedAt, "date")));
        blocks.Add(c.Row(c.L("Time", "وقت"), TimeOf(invoice.CreatedAt)));
        blocks.Add(c.Dashes());
        blocks.Add(c.Row(c.L("Patient", "مریض"), invoice.PatientName, bold: true));
        if (!string.IsNullOrWhiteSpace(invoice.PatientCode))
            blocks.Add(c.Row(c.L("Patient ID", "شماره مریض"), invoice.PatientCode!));
    }

    private static void AddItems(List<FrameworkElement> blocks, Context c, InvoiceDto invoice)
    {
        blocks.Add(c.Row(c.L("Exam", "معاینه"), c.L($"Amount ({Currency.Code})", $"مبلغ ({Currency.Code})"), bold: true, sizeFactor: 0.9));
        blocks.Add(c.Solid(1));
        foreach (var line in invoice.Lines)
        {
            var name = string.IsNullOrWhiteSpace(line.ExamNumber) ? line.ExamTypeName : $"{line.ExamTypeName}  ({line.ExamNumber})";
            blocks.Add(c.Row(name, Num(line.ListPrice)));
            if (line.DiscountAmount > 0)
            {
                var reason = string.IsNullOrWhiteSpace(line.DiscountReason) ? c.L("Discount", "تخفیف") : $"{c.L("Discount", "تخفیف")}: {line.DiscountReason}";
                blocks.Add(c.Row(reason, "-" + Num(line.DiscountAmount), sizeFactor: 0.85));
            }
        }
    }

    private static void AddTotals(List<FrameworkElement> blocks, Context c, InvoiceDto invoice)
    {
        var listTotal = invoice.Lines.Sum(l => l.ListPrice);
        var discountTotal = invoice.Lines.Sum(l => l.DiscountAmount);
        blocks.Add(c.Solid(1));
        if (discountTotal > 0)
        {
            blocks.Add(c.Row(c.L("Subtotal", "مجموع قبل از تخفیف"), Num(listTotal)));
            blocks.Add(c.Row(c.L("Discount", "تخفیف"), "-" + Num(discountTotal)));
        }

        // The grand total is the one line that is meant to be seen from across the counter.
        blocks.Add(c.Boxed(c.Row(c.L("TOTAL", "مجموع"), Currency.Format(invoice.Total), bold: true, sizeFactor: 1.35)));
    }

    private static void AddPayments(List<FrameworkElement> blocks, Context c, InvoiceDto invoice)
    {
        if (invoice.Payments.Count > 0)
        {
            blocks.Add(c.Text(c.L("Payments", "پرداخت‌ها"), 0.95, bold: true, c.Start));
            foreach (var payment in invoice.Payments)
            {
                var when = $"{CalendarFormat.Format(payment.Timestamp, "date")} {TimeOf(payment.Timestamp)}";
                blocks.Add(c.Row($"{when}  {MethodName(payment.Method, c.IsDari)}", Num(payment.Amount), sizeFactor: 0.9));
            }
        }

        blocks.Add(c.Solid(1));
        blocks.Add(c.Row(c.L("Amount paid", "مبلغ پرداخت شده"), Currency.Format(invoice.AmountPaid), bold: true));
        blocks.Add(invoice.Balance > 0
            ? c.Row(c.L("Balance due", "باقیمانده"), Currency.Format(invoice.Balance), bold: true, sizeFactor: 1.1)
            : c.Text(c.L("PAID IN FULL", "تمام پرداخت شد"), 1.05, bold: true, TextAlignment.Center));
    }

    private static void AddFooter(List<FrameworkElement> blocks, Context c, ReceiptPrintSettings settings)
    {
        blocks.Add(c.Dashes());
        var message = string.IsNullOrWhiteSpace(settings.FooterMessage) ? DefaultThanks(c.IsDari) : settings.FooterMessage!.Trim();
        blocks.Add(c.Text(message, 0.95, bold: false, c.Align(settings.FooterAlignment)));
    }

    // ---- helpers --------------------------------------------------------------------------------------------------

    private static string Num(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);

    internal static string TimeOf(DateTime dt)
    {
        if (dt.Kind == DateTimeKind.Utc) dt = dt.ToLocalTime();
        return dt.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    internal static string MethodName(PaymentMethod method, bool isDari) => method switch
    {
        PaymentMethod.Cash => isDari ? "نقد" : "Cash",
        PaymentMethod.Card => isDari ? "کارت" : "Card",
        _ => isDari ? "دیگر" : "Other",
    };

    // Everything that depends on the settings (font, spacing, width, language) lives here so the sections stay short.
    private sealed class Context
    {
        public ReceiptPrintSettings Settings { get; }
        public double Width { get; }
        public bool IsDari { get; }
        public double FontDip { get; }
        public double Gap => FontDip * 0.35 * Settings.LineSpacing;

        // The side text starts on: left for English, right for Dari.
        public TextAlignment Start => IsDari ? TextAlignment.Right : TextAlignment.Left;

        // Paper (A5/A6) pages: colour logo, navy headings and teal lines; the thermal roll stays plain black.
        public bool ColorLogo { get; init; }
        public Brush Heading => ColorLogo ? PrintPalette.Navy : Brushes.Black;
        public Brush Line => ColorLogo ? PrintPalette.Teal : Brushes.Black;

        public Context(ReceiptPrintSettings settings, double width, bool isDari)
        {
            Settings = settings;
            Width = width;
            IsDari = isDari;
            FontDip = settings.FontSize * 96.0 / 72.0;
        }

        public string L(string en, string dari) => IsDari ? dari : en;

        public TextAlignment Align(string value) => value switch
        {
            "Left" => TextAlignment.Left,
            "Right" => TextAlignment.Right,
            _ => TextAlignment.Center,
        };

        public HorizontalAlignment HAlign(string value) => value switch
        {
            "Left" => HorizontalAlignment.Left,
            "Right" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center,
        };

        public TextBlock Text(string text, double sizeFactor, bool bold, TextAlignment align, bool forceLtr = false, Brush? brush = null)
        {
            var size = FontDip * sizeFactor;
            var rtl = IsDari && !forceLtr;

            // WPF mirrors Left/Right inside a right-to-left text block; callers always mean the physical side.
            if (rtl && align == TextAlignment.Left) align = TextAlignment.Right;
            else if (rtl && align == TextAlignment.Right) align = TextAlignment.Left;

            return new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily(FontName),
                FontSize = size,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Foreground = brush ?? Brushes.Black,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = align,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                LineHeight = size * 1.15 * Settings.LineSpacing,
                FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                // Each line of a block is its own TextBlock; a small gap keeps them from touching.
                Margin = new Thickness(0, 0, 0, Gap * 0.5),
            };
        }

        // Label at the start edge, value at the end edge ("Date ......... 2026-11-12").
        public Grid Row(string label, string value, bool bold = false, double sizeFactor = 1.0)
        {
            var grid = new Grid { FlowDirection = IsDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = Text(label, sizeFactor, bold, IsDari ? TextAlignment.Right : TextAlignment.Left);
            left.Margin = new Thickness(0, 0, FontDip * 0.5, Gap * 0.5);
            Grid.SetColumn(left, 0);

            // Amounts, dates and ids are always written left-to-right.
            var right = Text(value, sizeFactor, bold, TextAlignment.Right, forceLtr: true);
            right.TextWrapping = TextWrapping.NoWrap;
            right.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(right, 1);

            grid.Children.Add(left);
            grid.Children.Add(right);
            return grid;
        }

        public FrameworkElement Dashes() => new Line
        {
            X1 = 0, X2 = Width, Y1 = 0, Y2 = 0,
            Stroke = Line,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 3, 2 },
            Margin = new Thickness(0, Gap * 0.5, 0, Gap),
        };

        public FrameworkElement Solid(double thickness) => new Border
        {
            Height = thickness,
            Background = Line,
            Margin = new Thickness(0, Gap * 0.4, 0, Gap * 0.6),
        };

        public FrameworkElement Boxed(UIElement inner) => new Border
        {
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 2, 0, 2),
            Padding = new Thickness(0, Gap * 0.6, 0, Gap * 0.2),
            Margin = new Thickness(0, Gap * 0.3, 0, Gap),
            Child = inner,
        };

        // |<--- 76 mm --->| : if either edge bar is missing on the paper, the content is being clipped.
        public FrameworkElement Ruler()
        {
            var mm = Width / 96.0 * 25.4;
            var border = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(2, 0, 2, 0),
                Margin = new Thickness(0, Gap * 0.5, 0, Gap * 0.5),
                Child = Text($"<-- {mm:0} mm -->", 0.85, bold: false, TextAlignment.Center, forceLtr: true),
            };
            return border;
        }

        // Logo as plain black-and-white-friendly grey on a white background (transparent PNGs would print as black blocks),
        // drawn at the printer's usual 203 dpi so thermal dithering has real detail to work with.
        public BitmapSource? MonochromeLogo(byte[] bytes)
        {
            var source = ClinicInfoService.ToImage(bytes) as BitmapSource;
            if (source is null || source.PixelWidth == 0 || source.PixelHeight == 0) return null;

            var maxWidth = Width * 0.6;
            var maxHeight = MmToDip(18);
            var scale = Math.Min(maxWidth / source.PixelWidth * (source.DpiX / 96.0), maxHeight / source.PixelHeight * (source.DpiY / 96.0));
            var width = Math.Max(8, source.PixelWidth / (source.DpiX / 96.0) * scale);
            var height = Math.Max(8, source.PixelHeight / (source.DpiY / 96.0) * scale);

            const double dpi = 203;
            var pixelWidth = (int)Math.Ceiling(width * dpi / 96.0);
            var pixelHeight = (int)Math.Ceiling(height * dpi / 96.0);

            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
                dc.DrawImage(source, new Rect(0, 0, width, height));
            }

            var target = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
            target.Render(visual);
            var gray = new FormatConvertedBitmap(target, PixelFormats.Gray8, null, 0);
            gray.Freeze();
            return gray;
        }
    }
}
