using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NasimXray.Client.Helpers;
using NasimXray.Client.Services.Receipt;
using NasimXray.Shared;
using NasimXray.Shared.Dtos.Billing;

namespace NasimXray.Client.Services;

// The invoice as it is printed on A5 / A6 paper: clinic header (logo and names centred - or, when the logo shows the name, logo left and contact right), title and number,
// a small box with the patient and the date, a real items table, payments on the left and the totals on the right, and the
// thank-you line at the foot. Only the header is coloured (logo, clinic names, rule); text is black; lines and the table
// header are teal. No border around the page. Designed at 440 DIP wide, then scaled to the sheet by PaperPrinter.
public static class InvoicePage
{
    public const double DesignWidth = 440;
    private const double SidePadding = 28;
    private const double MinHeight = 560;    // so the thank-you line sits near the bottom of a short invoice
    private const double Body = 11;
    private const double Small = 10;

    private static readonly Brush Ink = Brushes.Black;
    private static readonly Brush Muted = Freeze(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)));

    public static FrameworkElement Build(InvoiceDto invoice)
    {
        var settings = ClientSettings.Load().Receipt;
        var isDari = AppSession.Language == AppLanguage.Dari;
        var width = DesignWidth - 2 * SidePadding;

        var page = new Grid { Width = DesignWidth, MinHeight = MinHeight, Background = Brushes.White };
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // header
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // body
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });  // spacer
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });                       // footer

        var header = Header(width);
        header.Margin = new Thickness(SidePadding, 0, SidePadding, 0);
        Grid.SetRow(header, 0);
        page.Children.Add(header);

        var body = new StackPanel { Margin = new Thickness(SidePadding, 12, SidePadding, 0), FlowDirection = isDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        body.Children.Add(TitleRow(invoice, isDari));
        body.Children.Add(InfoBox(invoice, isDari));
        body.Children.Add(ItemsTable(invoice, isDari));
        body.Children.Add(Lower(invoice, isDari));
        Grid.SetRow(body, 1);
        page.Children.Add(body);

        var footer = new StackPanel { Margin = new Thickness(SidePadding, 14, SidePadding, 0), FlowDirection = isDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        footer.Children.Add(new Border { Height = 1.5, Background = PrintPalette.Teal, Margin = new Thickness(0, 0, 0, 6) });
        var message = string.IsNullOrWhiteSpace(settings.FooterMessage) ? ReceiptBuilder.DefaultThanks(isDari) : settings.FooterMessage!.Trim();
        footer.Children.Add(Text(message, Small, brush: Muted, center: true));
        Grid.SetRow(footer, 3);
        page.Children.Add(footer);

        return page;
    }

    // ---- header -----------------------------------------------------------------------------------------------------

    // Two layouts, always left-to-right like the report letterhead:
    //  - the logo already shows the clinic's name: logo on the left, tagline and contact details stacked on the right;
    //  - otherwise (the usual receipt look): logo centred, then the English name, the Dari name, the line under the name and the
    //    contact lines, all centred.
    private static FrameworkElement Header(double width)
    {
        var profile = ClinicInfoService.Profile;
        var root = new StackPanel { FlowDirection = FlowDirection.LeftToRight };

        if (ClinicInfoService.LogoReplacesName)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (ClinicInfoService.Logo is { } logo)
            {
                var image = new Image { Source = logo, MaxHeight = 70, MaxWidth = 170, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                row.Children.Add(image);
            }

            var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrWhiteSpace(profile?.Tagline))
                details.Children.Add(Text(profile!.Tagline!, Body, bold: true, brush: PrintPalette.Navy, end: true, forceLtr: IsLatin(profile.Tagline!)));
            foreach (var line in new[] { profile?.Address, profile?.Phone, profile?.Email })
                if (!string.IsNullOrWhiteSpace(line))
                    details.Children.Add(Text(line!, Small, brush: Muted, end: true, forceLtr: IsLatin(line!)));
            Grid.SetColumn(details, 1);
            row.Children.Add(details);
            root.Children.Add(row);
        }
        else
        {
            if (ClinicInfoService.Logo is { } logo)
            {
                var image = new Image { Source = logo, MaxHeight = 56, MaxWidth = 160, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                root.Children.Add(image);
            }

            var english = profile?.NameEnglish;
            var dari = profile?.NameDari;
            if (string.IsNullOrWhiteSpace(english) && string.IsNullOrWhiteSpace(dari)) english = ClinicInfoService.Title;
            if (!string.IsNullOrWhiteSpace(english))
                root.Children.Add(Text(english!, 17, bold: true, brush: PrintPalette.Navy, center: true, forceLtr: true));
            if (!string.IsNullOrWhiteSpace(dari))
                root.Children.Add(Text(dari!, 14, bold: true, brush: PrintPalette.Navy, center: true));
            if (!string.IsNullOrWhiteSpace(profile?.Tagline))
                root.Children.Add(Text(profile!.Tagline!, Small, brush: Muted, center: true, forceLtr: IsLatin(profile.Tagline!), margin: new Thickness(0, 2, 0, 0)));
            foreach (var line in new[] { profile?.Address, profile?.Phone, profile?.Email })
                if (!string.IsNullOrWhiteSpace(line))
                    root.Children.Add(Text(line!, Small, brush: Muted, center: true, forceLtr: IsLatin(line!)));
        }

        root.Children.Add(new Border { Height = 2, Background = PrintPalette.Navy, Margin = new Thickness(0, 8, 0, 0) });
        return root;
    }

    // ---- body -------------------------------------------------------------------------------------------------------

    private static FrameworkElement TitleRow(InvoiceDto invoice, bool isDari)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(Text(L(isDari, "INVOICE", "فاکتور"), 17, bold: true, brush: Ink));

        var number = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
        number.Children.Add(Text(L(isDari, "No.", "شماره"), Body, brush: Muted));
        number.Children.Add(Text(invoice.Id.ToString(CultureInfo.InvariantCulture), Body, bold: true, forceLtr: true, margin: new Thickness(4, 0, 0, 0)));
        Grid.SetColumn(number, 1);
        grid.Children.Add(number);
        return grid;
    }

    // Patient on one side; date, time and who received the payment on the other.
    private static FrameworkElement InfoBox(InvoiceDto invoice, bool isDari)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var patient = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
        patient.Children.Add(Text(L(isDari, "Patient", "مریض"), Small, brush: Muted));
        patient.Children.Add(Text(invoice.PatientName, 12, bold: true));
        if (!string.IsNullOrWhiteSpace(invoice.PatientCode))
        {
            patient.Children.Add(Text(L(isDari, "Patient ID", "شماره مریض"), Small, brush: Muted, margin: new Thickness(0, 4, 0, 0)));
            patient.Children.Add(Text(invoice.PatientCode!, Body));
        }
        var left = new Border { BorderBrush = PrintPalette.TealSoft, BorderThickness = isDari ? new Thickness(0, 0, 0, 0) : new Thickness(0, 0, 0.5, 0), Child = patient };
        if (isDari) left.BorderThickness = new Thickness(0.5, 0, 0, 0);

        var meta = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };
        meta.Children.Add(KeyValue(L(isDari, "Date", "تاریخ"), CalendarFormat.Format(invoice.CreatedAt, "date")));
        meta.Children.Add(KeyValue(L(isDari, "Time", "وقت"), ReceiptBuilder.TimeOf(invoice.CreatedAt)));
        var receivedBy = invoice.Payments.FirstOrDefault(p => !p.IsRefund && !string.IsNullOrWhiteSpace(p.ReceivedByName))?.ReceivedByName;
        if (!string.IsNullOrWhiteSpace(receivedBy))
            meta.Children.Add(KeyValue(L(isDari, "Received by", "دریافت‌کننده"), receivedBy!, valueLtr: false));
        Grid.SetColumn(meta, 1);

        grid.Children.Add(left);
        grid.Children.Add(meta);
        return new Border { BorderBrush = PrintPalette.Teal, BorderThickness = new Thickness(1), Child = grid };
    }

    // Row, #, exam (and the discount reason under it), exam no., price, discount, amount.
    private static FrameworkElement ItemsTable(InvoiceDto invoice, bool isDari)
    {
        var grid = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        foreach (var w in new[] { 20.0, double.NaN, 70, 58, 50, 66 })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = double.IsNaN(w) ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });

        var heads = new[] { "#", L(isDari, "Exam", "معاینه"), L(isDari, "Exam no.", "شماره معاینه"), L(isDari, "Price", "قیمت"), L(isDari, "Disc.", "تخفیف"), L(isDari, "Amount", "مبلغ") };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var headerBack = new Border { Background = PrintPalette.TealTint, BorderBrush = PrintPalette.Teal, BorderThickness = new Thickness(0, 1, 0, 1) };
        Grid.SetRow(headerBack, 0); Grid.SetColumnSpan(headerBack, 6);
        grid.Children.Add(headerBack);
        for (var c = 0; c < 6; c++)
            Cell(grid, 0, c, Text(heads[c], Small, bold: true), numeric: c >= 3, pad: 5);

        var r = 1;
        foreach (var line in invoice.Lines)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new StackPanel();
            name.Children.Add(Text(line.ExamTypeName, Body));
            if (line.DiscountAmount > 0 && !string.IsNullOrWhiteSpace(line.DiscountReason))
                name.Children.Add(Text($"{L(isDari, "Discount", "تخفیف")}: {line.DiscountReason}", Small, brush: Muted));

            Cell(grid, r, 0, Text(r.ToString(CultureInfo.InvariantCulture), Body), numeric: false, pad: 6);
            Cell(grid, r, 1, name, numeric: false, pad: 6);
            Cell(grid, r, 2, Text(line.ExamNumber ?? "—", Body), numeric: false, pad: 6);
            Cell(grid, r, 3, Text(Num(line.ListPrice), Body, forceLtr: true), numeric: true, pad: 6);
            Cell(grid, r, 4, Text(line.DiscountAmount > 0 ? "-" + Num(line.DiscountAmount) : "—", Body, forceLtr: true), numeric: true, pad: 6);
            Cell(grid, r, 5, Text(Num(line.Price), Body, forceLtr: true), numeric: true, pad: 6);

            var rule = new Border { BorderBrush = PrintPalette.TealSoft, BorderThickness = new Thickness(0, 0, 0, 0.5) };
            Grid.SetRow(rule, r); Grid.SetColumnSpan(rule, 6);
            grid.Children.Insert(0, rule);
            r++;
        }

        var end = new Border { BorderBrush = PrintPalette.Teal, BorderThickness = new Thickness(0, 0, 0, 1), Height = 1 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(end, r); Grid.SetColumnSpan(end, 6);
        grid.Children.Add(end);
        return grid;
    }

    // Payments on one side, the totals on the other.
    private static FrameworkElement Lower(InvoiceDto invoice, bool isDari)
    {
        var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });

        var payments = new StackPanel();
        if (invoice.Payments.Count > 0)
        {
            payments.Children.Add(Text(L(isDari, "Payments", "پرداخت‌ها"), Body, bold: true, margin: new Thickness(0, 0, 0, 3)));
            foreach (var p in invoice.Payments)
            {
                var when = $"{CalendarFormat.Format(p.Timestamp, "date")} {ReceiptBuilder.TimeOf(p.Timestamp)}  ·  {ReceiptBuilder.MethodName(p.Method, isDari)}";
                var line = new Grid();
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.Children.Add(Text(when, Small, brush: Muted));
                var amount = Text(Num(p.Amount), Small, forceLtr: true);
                amount.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(amount, 1);
                line.Children.Add(amount);
                payments.Children.Add(new Border { BorderBrush = PrintPalette.TealSoft, BorderThickness = new Thickness(0, 0, 0, 0.5), Padding = new Thickness(0, 3, 0, 3), Child = line });
            }
        }
        grid.Children.Add(payments);

        var listTotal = invoice.Lines.Sum(l => l.ListPrice);
        var discountTotal = invoice.Lines.Sum(l => l.DiscountAmount);
        var totals = new StackPanel();
        if (discountTotal > 0)
        {
            totals.Children.Add(KeyValue(L(isDari, "Subtotal", "مجموع قبل از تخفیف"), Num(listTotal)));
            totals.Children.Add(KeyValue(L(isDari, "Discount", "تخفیف"), "-" + Num(discountTotal)));
        }
        var total = KeyValue(L(isDari, "TOTAL", "مجموع"), Currency.Format(invoice.Total), bold: true, size: 13);
        totals.Children.Add(new Border
        {
            BorderBrush = PrintPalette.Teal, BorderThickness = new Thickness(0, 1.5, 0, 1.5), Padding = new Thickness(0, 4, 0, 4),
            Margin = new Thickness(0, 3, 0, 3), Child = total,
        });
        totals.Children.Add(KeyValue(L(isDari, "Amount paid", "مبلغ پرداخت شده"), Currency.Format(invoice.AmountPaid)));
        totals.Children.Add(invoice.Balance > 0
            ? KeyValue(L(isDari, "Balance due", "باقیمانده"), Currency.Format(invoice.Balance), bold: true)
            : Text(L(isDari, "PAID IN FULL", "تمام پرداخت شد"), Body, bold: true, center: true, margin: new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(totals, 2);
        grid.Children.Add(totals);
        return grid;
    }

    // ---- pieces -----------------------------------------------------------------------------------------------------

    // Label at the start edge, value at the end edge.
    private static Grid KeyValue(string label, string value, bool bold = false, double size = Body, bool valueLtr = true)
    {
        var grid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(Text(label, size, bold: bold, brush: bold ? Ink : Muted, margin: new Thickness(0, 0, 8, 0)));
        var v = Text(value, size, bold: bold, forceLtr: valueLtr);
        v.TextWrapping = TextWrapping.NoWrap;
        v.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(v, 1);
        grid.Children.Add(v);
        return grid;
    }

    private static void Cell(Grid grid, int row, int column, UIElement content, bool numeric, double pad)
    {
        if (content is FrameworkElement fe) fe.HorizontalAlignment = numeric ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        var cell = new Border { Padding = new Thickness(4, pad * 0.8, 4, pad * 0.8), Child = content };
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    // end: the text sits at the right edge of its column (used by the header's contact block; always a left-to-right container).
    private static TextBlock Text(string text, double size, bool bold = false, Brush? brush = null, bool center = false, bool forceLtr = false,
        bool end = false, Thickness? margin = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = brush ?? Ink,
            TextWrapping = TextWrapping.Wrap,
            Margin = margin ?? new Thickness(0),
        };
        if (center) block.TextAlignment = TextAlignment.Center;
        if (forceLtr) block.FlowDirection = FlowDirection.LeftToRight;
        else if (end) block.FlowDirection = FlowDirection.RightToLeft;
        if (end) block.HorizontalAlignment = HorizontalAlignment.Right;
        return block;
    }

    private static string Num(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);

    private static string L(bool isDari, string en, string dari) => isDari ? dari : en;

    private static bool IsLatin(string text) => text.Length > 0 && text.All(ch => ch < 0x0590 || ch > 0x08FF);

    private static Brush Freeze(SolidColorBrush brush) { brush.Freeze(); return brush; }
}
