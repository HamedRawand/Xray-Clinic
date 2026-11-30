using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NasimXray.Client.Helpers;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.ExamOrders;
using NasimXray.Shared.Dtos.Patients;
using NasimXray.Shared.Dtos.Reports;

namespace NasimXray.Client.Reporting;

// Everything the generated parts of a report (letterhead, patient block, measurements, footer) are drawn from.
// It all comes from the existing records, so a radiologist never types a patient's name or age into a report.
public sealed class ReportInfo
{
    public required PatientDto Patient { get; init; }
    public required ExamOrderDto Order { get; init; }
    public string? ReportedByName { get; set; }
    public bool IsFinalized { get; set; }
    public List<(string Label, string Value)> Measurements { get; set; } = [];
    public bool IsDari { get; set; } = AppSession.Language == AppLanguage.Dari;

    public string PatientLine => string.IsNullOrWhiteSpace(Patient.PatientCode) ? Patient.FullName : $"{Patient.FullName} ({Patient.PatientCode})";
    public DateTime ExamDate => Order.PerformedAt ?? Order.CreatedAt;
}

// The parts of the page the radiologist does not edit: the letterhead and patient block at the top of the first page,
// a small running header on the following pages, and the footer with the page number. Drawn in the colours of the clinic's
// logo (navy letterhead and running-header names, teal lines and field backgrounds, see PrintPalette) with the logo in colour; all other text stays black; a monochrome printer still
// reproduces it, as shades of grey. When the clinic says its logo already contains the name, the letterhead is the logo (larger)
// on the left and the tagline and contact details on the right, with no typed name.
public static class ReportHeader
{
    private const string FontName = "Segoe UI";
    private static readonly Brush Ink = Brushes.Black;
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44));
    private static readonly Brush Label = PrintPalette.TealTint;     // field label background
    private static readonly Brush Rule = PrintPalette.TealSoft;      // thin grid lines
    private static readonly Brush Accent = PrintPalette.Navy;        // headings, clinic names, outlines, main rules
    private static readonly Brush Teal = PrintPalette.Teal;          // running header / footer lines

    static ReportHeader()
    {
        Ink.Freeze(); Muted.Freeze();
    }

    // Letterhead, report title, patient/exam block and (when there are values) the measurements table.
    // prePrinted: the paper already carries the clinic's letterhead, so only the title, patient block and measurements are drawn.
    public static FrameworkElement BuildFirstPage(ReportInfo info, double width, bool prePrinted = false)
    {
        var panel = new StackPanel { Width = width, FlowDirection = FlowDirection.LeftToRight };
        if (!prePrinted) panel.Children.Add(Letterhead(info, width));
        panel.Children.Add(Text(L(info, info.IsFinalized ? "DIAGNOSTIC REPORT" : "DIAGNOSTIC REPORT — DRAFT", info.IsFinalized ? "گزارش تشخیصی" : "گزارش تشخیصی — پیش‌نویس"),
            15, bold: true, TextAlignment.Center, new Thickness(0, prePrinted ? 0 : 10, 0, 8), info));
        panel.Children.Add(PatientBlock(info));
        if (info.Measurements.Count > 0) panel.Children.Add(MeasurementsBlock(info));
        panel.Children.Add(new Border { Height = 8 });
        return panel;
    }

    // One line above the body on pages after the first: who this report is about.
    public static FrameworkElement BuildRunningHeader(ReportInfo info, double width)
    {
        var grid = new Grid { Width = width, FlowDirection = info.IsDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = Text(ClinicInfoService.Title, 8.5, bold: true, info.IsDari ? TextAlignment.Right : TextAlignment.Left, new Thickness(0), info, brush: Accent);
        var right = Text($"{info.PatientLine}  ·  {info.Order.ExamTypeName}", 8.5, bold: false, TextAlignment.Right, new Thickness(0), info);
        right.TextWrapping = TextWrapping.NoWrap;
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);

        return new Border { Width = width, BorderBrush = Teal, BorderThickness = new Thickness(0, 0, 0, 1.25), Padding = new Thickness(0, 0, 0, 3), Child = grid };
    }

    // For pre-printed paper (which already has the clinic name and contact line): the patient on the pages after the
    // first, and "Page 2 of 3" when the report has more than one page. Null when there is nothing to print.
    public static FrameworkElement? BuildPrePrintedStrip(ReportInfo info, double width, int page, int pageCount)
    {
        var showPatient = page > 1;
        var showPage = pageCount > 1;
        if (!showPatient && !showPage) return null;

        var grid = new Grid { Width = width, FlowDirection = info.IsDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        if (showPatient)
            grid.Children.Add(Text($"{info.PatientLine}  ·  {info.Order.ExamTypeName}", 8.5, bold: false, info.IsDari ? TextAlignment.Right : TextAlignment.Left, new Thickness(0), info));
        if (showPage)
        {
            var right = Text(string.Format(CultureInfo.InvariantCulture, L(info, "Page {0} of {1}", "صفحه {0} از {1}"), page, pageCount), 8.5, bold: true, TextAlignment.Right, new Thickness(0), info);
            right.TextWrapping = TextWrapping.NoWrap;
            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
        }
        return grid;
    }

    // Contact line and "Page 2 of 3". pageCount may be 0 while the count is still being worked out.
    public static FrameworkElement BuildFooter(ReportInfo info, double width, int page, int pageCount)
    {
        var profile = ClinicInfoService.Profile;
        var contact = string.Join("  ·  ", new[] { profile?.Address, profile?.Phone, profile?.Email }.Where(x => !string.IsNullOrWhiteSpace(x)));

        var grid = new Grid { Width = width, FlowDirection = info.IsDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = Text(contact, 8, bold: false, info.IsDari ? TextAlignment.Right : TextAlignment.Left, new Thickness(0), info);
        left.Foreground = Muted;
        var pageText = pageCount > 0
            ? string.Format(CultureInfo.InvariantCulture, L(info, "Page {0} of {1}", "صفحه {0} از {1}"), page, pageCount)
            : string.Format(CultureInfo.InvariantCulture, L(info, "Page {0}", "صفحه {0}"), page);
        var right = Text(pageText, 8.5, bold: true, TextAlignment.Right, new Thickness(0), info);
        right.TextWrapping = TextWrapping.NoWrap;
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);

        return new Border { Width = width, BorderBrush = Teal, BorderThickness = new Thickness(0, 1.25, 0, 0), Padding = new Thickness(0, 3, 0, 0), Child = grid };
    }

    // ---- pieces ---------------------------------------------------------------------------------------------------

    private static FrameworkElement Letterhead(ReportInfo info, double width)
    {
        var profile = ClinicInfoService.Profile;
        var english = profile?.NameEnglish;
        var dari = profile?.NameDari;
        if (string.IsNullOrWhiteSpace(english) && string.IsNullOrWhiteSpace(dari)) english = ClinicInfoService.Title;
        var contact = string.Join("  ·  ", new[] { profile?.Address, profile?.Phone, profile?.Email }.Where(x => !string.IsNullOrWhiteSpace(x)));

        var outer = new StackPanel { Width = width };
        if (ClinicInfoService.LogoReplacesName) return LogoLetterhead(info, width, profile);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        if (ClinicInfoService.LogoBytes is { Length: > 0 } && ClinicInfoService.Logo is { } logo)
        {
            var image = new Image { Source = FlattenLogo(logo), Height = 56, Margin = new Thickness(0, 0, 12, 0), Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            row.Children.Add(image);
        }

        var names = new Grid { VerticalAlignment = VerticalAlignment.Center };
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (!string.IsNullOrWhiteSpace(english))
            names.Children.Add(Text(english!, 17, bold: true, TextAlignment.Left, new Thickness(0), info, forceLtr: true, brush: Accent));
        if (!string.IsNullOrWhiteSpace(dari))
        {
            var d = Text(dari!, 17, bold: true, TextAlignment.Right, new Thickness(0), info, brush: Accent);
            d.FlowDirection = FlowDirection.RightToLeft;
            d.TextAlignment = TextAlignment.Left; // mirrored inside a right-to-left block: this is the right edge
            Grid.SetColumn(d, 1);
            names.Children.Add(d);
        }
        Grid.SetColumn(names, 1);
        row.Children.Add(names);
        outer.Children.Add(row);

        if (!string.IsNullOrWhiteSpace(profile?.Tagline))
            outer.Children.Add(Text(profile!.Tagline, 9.5, bold: false, TextAlignment.Left, new Thickness(0, 4, 0, 0), info, forceLtr: !info.IsDari, brush: Muted));
        if (contact.Length > 0)
            outer.Children.Add(Text(contact, 8.5, bold: false, TextAlignment.Left, new Thickness(0, 1, 0, 0), info, forceLtr: !info.IsDari, brush: Muted));
        outer.Children.Add(new Border { Height = 2, Background = Accent, Margin = new Thickness(0, 8, 0, 0) });
        return outer;
    }

    // The logo already shows the clinic's name: the logo (larger) on the left, the tagline and contact details stacked on the right.
    private static FrameworkElement LogoLetterhead(ReportInfo info, double width, NasimXray.Shared.Dtos.Clinic.ClinicProfileDto? profile)
    {
        var outer = new StackPanel { Width = width };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var image = new Image { Source = FlattenLogo(ClinicInfoService.Logo!), MaxHeight = 82, MaxWidth = width * 0.5, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        row.Children.Add(image);

        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        if (!string.IsNullOrWhiteSpace(profile?.Tagline))
            details.Children.Add(Text(profile!.Tagline, 10, bold: true, TextAlignment.Right, new Thickness(0, 0, 0, 3), info, brush: Accent));
        foreach (var line in new[] { profile?.Address, profile?.Phone, profile?.Email })
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            details.Children.Add(Text(line!, 9, bold: false, TextAlignment.Right, new Thickness(0, 0, 0, 1), info,
                forceLtr: line == profile?.Phone || line == profile?.Email || !info.IsDari, brush: Muted));
        }
        Grid.SetColumn(details, 1);
        row.Children.Add(details);
        outer.Children.Add(row);
        outer.Children.Add(new Border { Height = 2, Background = Accent, Margin = new Thickness(0, 8, 0, 0) });
        return outer;
    }

    // Name, ID, age, sex, exam date, exam type, referring physician and exam number in a ruled two-column-pair grid.
    private static FrameworkElement PatientBlock(ReportInfo info)
    {
        var p = info.Patient;
        var o = info.Order;
        var rows = new (string, string, string, string)[]
        {
            (L(info, "Patient name", "نام مریض"), p.FullName, L(info, "Patient ID", "شماره مریض"), p.PatientCode ?? "—"),
            (L(info, "Age", "سن"), AgeText(p.DateOfBirth, info.ExamDate, info.IsDari), L(info, "Gender", "جنسیت"), SexText(p.Sex, info.IsDari)),
            (L(info, "Exam date", "تاریخ معاینه"), CalendarFormat.Format(info.ExamDate, "date"), L(info, "Exam type", "نوع معاینه"), o.ExamTypeName),
            (L(info, "Referring physician", "داکتر رجعت‌دهنده"), string.IsNullOrWhiteSpace(o.ReferringPhysicianName) ? "—" : o.ReferringPhysicianName!,
                L(info, "Exam no.", "شماره معاینه"), o.ExamNumber ?? "—"),
        };

        var grid = new Grid { FlowDirection = info.IsDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });

        for (var r = 0; r < rows.Length; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var (l1, v1, l2, v2) = rows[r];
            AddCell(grid, r, 0, l1, label: true, info);
            AddCell(grid, r, 1, v1, label: false, info);
            AddCell(grid, r, 2, l2, label: true, info);
            AddCell(grid, r, 3, v2, label: false, info);
        }

        return new Border { BorderBrush = Accent, BorderThickness = new Thickness(1), Child = grid, FlowDirection = FlowDirection.LeftToRight };
    }

    private static void AddCell(Grid grid, int row, int column, string text, bool label, ReportInfo info)
    {
        var block = Text(text, 9.5, bold: label, info.IsDari ? TextAlignment.Right : TextAlignment.Left, new Thickness(0), info);
        // Ids, dates and numbers read left-to-right even in a Dari report.
        if (!label && IsLatin(text)) { block.FlowDirection = FlowDirection.LeftToRight; block.TextAlignment = info.IsDari ? TextAlignment.Right : TextAlignment.Left; }

        var cell = new Border
        {
            Background = label ? Label : Brushes.White,
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, row == 0 ? 0 : 0.75, column == 3 ? 0 : 0.75, 0),
            Padding = new Thickness(7, 4, 7, 4),
            Child = block,
        };
        // Within a right-to-left grid the borders must follow the mirrored order.
        if (info.IsDari) cell.BorderThickness = new Thickness(column == 3 ? 0 : 0.75, row == 0 ? 0 : 0.75, 0, 0);
        Grid.SetRow(cell, row);
        Grid.SetColumn(cell, column);
        grid.Children.Add(cell);
    }

    private static FrameworkElement MeasurementsBlock(ReportInfo info)
    {
        var outer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        outer.Children.Add(Text(L(info, "Measurements", "اندازه‌گیری‌ها"), 10, bold: true, info.IsDari ? TextAlignment.Right : TextAlignment.Left, new Thickness(0, 0, 0, 3), info));

        var grid = new Grid { FlowDirection = info.IsDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
        for (var c = 0; c < 4; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c % 2 == 0 ? 1.4 : 1.0, GridUnitType.Star) });

        var pairs = info.Measurements;
        var rowCount = (pairs.Count + 1) / 2;
        for (var r = 0; r < rowCount; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < pairs.Count; i++)
        {
            var row = i / 2;
            var col = (i % 2) * 2;
            AddCell(grid, row, col, pairs[i].Label, label: true, info);
            AddCell(grid, row, col + 1, pairs[i].Value, label: false, info);
        }
        outer.Children.Add(new Border { BorderBrush = Accent, BorderThickness = new Thickness(1), Child = grid, FlowDirection = FlowDirection.LeftToRight });
        return outer;
    }

    // ---- helpers --------------------------------------------------------------------------------------------------

    private static string L(ReportInfo info, string en, string dari) => info.IsDari ? dari : en;

    private static TextBlock Text(string text, double points, bool bold, TextAlignment align, Thickness margin, ReportInfo info, bool forceLtr = false, Brush? brush = null)
    {
        var rtl = info.IsDari && !forceLtr;
        // WPF mirrors Left/Right inside a right-to-left block; callers here always mean the physical side.
        if (rtl && align == TextAlignment.Left) align = TextAlignment.Right;
        else if (rtl && align == TextAlignment.Right) align = TextAlignment.Left;

        return new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily(FontName),
            FontSize = points * 96.0 / 72.0,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = brush ?? Ink,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = align,
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Margin = margin,
        };
    }

    private static bool IsLatin(string text) => text.Length > 0 && text.All(ch => ch < 0x0590 || ch > 0x08FF);

    private static ImageSource FlattenLogo(ImageSource source)
    {
        // A transparent logo would print as a black block on some printers: flatten it onto white, keeping its colours.
        if (source is not System.Windows.Media.Imaging.BitmapSource bitmap) return source;
        var visual = new DrawingVisual();
        var width = bitmap.PixelWidth * 96.0 / bitmap.DpiX;
        var height = bitmap.PixelHeight * 96.0 / bitmap.DpiY;
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            dc.DrawImage(bitmap, new Rect(0, 0, width, height));
        }
        var target = new System.Windows.Media.Imaging.RenderTargetBitmap(bitmap.PixelWidth, bitmap.PixelHeight, bitmap.DpiX, bitmap.DpiY, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    public static string AgeText(DateTime? dateOfBirth, DateTime on, bool isDari)
    {
        if (dateOfBirth is not { } dob) return "—";
        if (dob.Kind == DateTimeKind.Utc) dob = dob.ToLocalTime();
        if (on.Kind == DateTimeKind.Utc) on = on.ToLocalTime();
        if (dob > on) return "—";

        var years = on.Year - dob.Year;
        if (on < dob.AddYears(years)) years--;
        if (years >= 1) return isDari ? $"{years} سال" : $"{years} {(years == 1 ? "year" : "years")}";

        var months = (on.Year - dob.Year) * 12 + on.Month - dob.Month;
        if (on.Day < dob.Day) months--;
        if (months >= 1) return isDari ? $"{months} ماه" : $"{months} {(months == 1 ? "month" : "months")}";

        var days = Math.Max(0, (int)(on.Date - dob.Date).TotalDays);
        return isDari ? $"{days} روز" : $"{days} {(days == 1 ? "day" : "days")}";
    }

    private static string SexText(string? sex, bool isDari) => sex switch
    {
        "Male" => isDari ? "مذکر" : "Male",
        "Female" => isDari ? "مؤنث" : "Female",
        { Length: > 0 } other => other,
        _ => "—",
    };
}
