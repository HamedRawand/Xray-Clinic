using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// The clinic's built-in report templates (the radiologist's own are stored on the server). A template is only the body
// of a report: the letterhead and the patient/exam block are generated for every report, so none of them repeats
// patient information. Text such as [[ExamType]] is replaced with the real value when the template is applied.
public static class ReportTemplates
{
    public sealed record BuiltIn(string Key, string TitleEn, string TitleDari, Func<bool, FlowDocument> Build);

    public static readonly IReadOnlyList<BuiltIn> All =
    [
        new("radiology", "Radiology report", "راپور رادیولوژی", BuildRadiology),
        new("xray", "X-ray report", "راپور ایکس‌ری", BuildXray),
        new("ultrasound", "Ultrasound report", "راپور سونوگرافی", BuildUltrasound),
        new("echo", "Echocardiography report", "راپور اکوکاردیوگرافی", BuildEcho),
        new("blank", "Blank page", "صفحه خالی", _ => ReportDocumentIO.CreateBlank()),
    ];

    public static readonly string[] Tokens = ["[[ExamType]]", "[[ExamDate]]", "[[PatientName]]", "[[Referring]]", "[[Radiologist]]"];

    // Fills the tokens in every run of the document.
    public static void FillTokens(FlowDocument document, ReportInfo info, string? radiologistName)
    {
        var values = new Dictionary<string, string>
        {
            ["[[ExamType]]"] = info.Order.ExamTypeName,
            ["[[ExamDate]]"] = Helpers.CalendarFormat.Format(info.ExamDate, "date"),
            ["[[PatientName]]"] = info.Patient.FullName,
            ["[[Referring]]"] = info.Order.ReferringPhysicianName ?? string.Empty,
            ["[[Radiologist]]"] = radiologistName ?? string.Empty,
        };

        // Collected first: changing a run's text while walking the document would invalidate the walk.
        foreach (var run in Runs(document).ToList())
        {
            if (!run.Text.Contains("[[")) continue;
            var text = run.Text;
            foreach (var (token, value) in values) text = text.Replace(token, value, StringComparison.OrdinalIgnoreCase);
            if (text != run.Text) run.Text = text;
        }
    }

    // The reverse of FillTokens, for saving a template from a report that is already filled in: this patient's name, the
    // exam type, date, referring physician and radiologist go back to their tokens, so a saved template never carries
    // one patient's details into the next report.
    public static void TokenizeForSave(FlowDocument document, ReportInfo info, string? radiologistName)
    {
        var pairs = new (string? Value, string Token)[]
        {
            (info.Order.ExamTypeName, "[[ExamType]]"),
            (Helpers.CalendarFormat.Format(info.ExamDate, "date"), "[[ExamDate]]"),
            (info.Patient.FullName, "[[PatientName]]"),
            (info.Order.ReferringPhysicianName, "[[Referring]]"),
            (radiologistName, "[[Radiologist]]"),
        };

        // Longest value first, so a short value never breaks up a longer one that contains it. Very short values are
        // left alone: they would match inside ordinary words.
        var replacements = pairs.Where(p => p.Value is { Length: >= 3 }).OrderByDescending(p => p.Value!.Length).ToList();
        foreach (var run in Runs(document).ToList())
        {
            var text = run.Text;
            foreach (var (value, token) in replacements) text = text.Replace(value!, token, StringComparison.Ordinal);
            if (text != run.Text) run.Text = text;
        }
    }

    private static IEnumerable<Run> Runs(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is Run run) yield return run;
            else if (child is DependencyObject d)
                foreach (var inner in Runs(d)) yield return inner;
        }
    }

    // ---- built-in bodies ------------------------------------------------------------------------------------------

    private sealed class Words(bool dari)
    {
        public bool Dari { get; } = dari;
        public string T(string en, string da) => Dari ? da : en;
    }

    private static FlowDocument BuildRadiology(bool dari)
    {
        var w = new Words(dari);
        var doc = Start(dari);
        Section(doc, dari, w.T("Clinical history", "تاریخچه کلینیکی"));
        Section(doc, dari, w.T("Examination / Procedure", "معاینه / پروسیجر"), "[[ExamType]]");
        Section(doc, dari, w.T("Findings", "یافته‌ها"));
        Section(doc, dari, w.T("Impression / Conclusion", "نتیجه‌گیری"));
        Section(doc, dari, w.T("Recommendations", "توصیه‌ها"));
        Signature(doc, w);
        return doc;
    }

    private static FlowDocument BuildXray(bool dari)
    {
        var w = new Words(dari);
        var doc = Start(dari);
        Section(doc, dari, w.T("Clinical history", "تاریخچه کلینیکی"));
        Section(doc, dari, w.T("Examination / Views", "معاینه / نماها"), "[[ExamType]]");
        Section(doc, dari, w.T("Findings", "یافته‌ها"));
        Section(doc, dari, w.T("Impression", "نتیجه‌گیری"));
        Signature(doc, w);
        return doc;
    }

    private static FlowDocument BuildUltrasound(bool dari)
    {
        var w = new Words(dari);
        var doc = Start(dari);
        Section(doc, dari, w.T("Clinical history", "تاریخچه کلینیکی"));
        Section(doc, dari, w.T("Examination", "معاینه"), "[[ExamType]]");
        Heading(doc, dari, w.T("Findings", "یافته‌ها"));
        doc.Blocks.Add(FindingsTable(dari, w.T("Organ", "عضو"), w.T("Findings", "یافته‌ها"), new[]
        {
            w.T("Liver", "جگر"), w.T("Gallbladder", "کیسه صفرا"), w.T("Pancreas", "لوزالمعده"), w.T("Spleen", "طحال"),
            w.T("Kidneys", "گرده‌ها"), w.T("Urinary bladder", "مثانه"), w.T("Other", "سایر"),
        }));
        Section(doc, dari, w.T("Impression", "نتیجه‌گیری"));
        Signature(doc, w);
        return doc;
    }

    private static FlowDocument BuildEcho(bool dari)
    {
        var w = new Words(dari);
        var doc = Start(dari);
        Section(doc, dari, w.T("Clinical history", "تاریخچه کلینیکی"));
        Heading(doc, dari, w.T("Measurements", "اندازه‌گیری‌ها"));
        doc.Blocks.Add(FindingsTable(dari, w.T("Parameter", "پارامتر"), w.T("Value", "مقدار"), new[]
        {
            w.T("LV ejection fraction (%)", "کسر پمپاژ بطن چپ (%)"), w.T("LV end-diastolic diameter (mm)", "قطر پایان دیاستول بطن چپ (mm)"),
            w.T("LV end-systolic diameter (mm)", "قطر پایان سیستول بطن چپ (mm)"), w.T("Interventricular septum (mm)", "دیواره بین بطنی (mm)"),
            w.T("Left atrium (mm)", "دهلیز چپ (mm)"), w.T("Aortic root (mm)", "ریشه ابهر (mm)"), w.T("Pulmonary artery pressure (mmHg)", "فشار شریان ریوی (mmHg)"),
        }));
        Section(doc, dari, w.T("Findings", "یافته‌ها"));
        Section(doc, dari, w.T("Conclusion", "نتیجه‌گیری"));
        Signature(doc, w);
        return doc;
    }

    // ---- pieces ---------------------------------------------------------------------------------------------------

    private static FlowDocument Start(bool dari)
    {
        var doc = ReportDocumentIO.NewDocument();
        return doc;
    }

    private static Paragraph P(bool dari, string? text = null, bool bold = false, double? size = null)
    {
        var p = ReportDocumentIO.NewParagraph(text, bold, size);
        if (dari) p.FlowDirection = FlowDirection.RightToLeft;
        return p;
    }

    private static void Heading(FlowDocument doc, bool dari, string title)
    {
        var heading = P(dari, title, bold: true, size: ReportDocumentIO.DefaultFontSize * 1.15);
        heading.Margin = new Thickness(0, 10, 0, 3);
        heading.KeepWithNext = true;
        doc.Blocks.Add(heading);
    }

    // A heading, an optional first line (a token), and an empty paragraph to write in.
    private static void Section(FlowDocument doc, bool dari, string title, string? firstLine = null)
    {
        Heading(doc, dari, title);
        if (firstLine is not null) doc.Blocks.Add(P(dari, firstLine));
        doc.Blocks.Add(P(dari));
    }

    private static void Signature(FlowDocument doc, Words w)
    {
        Heading(doc, w.Dari, w.T("Radiologist", "رادیولوژیست"));
        doc.Blocks.Add(P(w.Dari, "[[Radiologist]]"));
        doc.Blocks.Add(P(w.Dari, w.T("Signature: ____________________", "امضا: ____________________")));
    }

    // Two-column table, bordered, with a shaded header row; the first column holds the labels.
    private static Table FindingsTable(bool dari, string head1, string head2, string[] labels)
    {
        var table = TableOps.CreateTable(labels.Length + 1, 2);
        if (dari) table.FlowDirection = FlowDirection.RightToLeft;
        table.Columns[0].Width = new GridLength(2, GridUnitType.Star);
        table.Columns[1].Width = new GridLength(3, GridUnitType.Star);

        var rows = TableOps.Rows(table);
        SetCell(rows[0].Cells[0], head1, bold: true, dari);
        SetCell(rows[0].Cells[1], head2, bold: true, dari);
        foreach (var cell in rows[0].Cells) cell.Background = new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB));

        for (var i = 0; i < labels.Length; i++)
        {
            SetCell(rows[i + 1].Cells[0], labels[i], bold: false, dari);
            SetCell(rows[i + 1].Cells[1], null, bold: false, dari);
        }
        return table;
    }

    private static void SetCell(TableCell cell, string? text, bool bold, bool dari)
    {
        cell.Blocks.Clear();
        cell.Blocks.Add(P(dari, text, bold));
        ((Paragraph)cell.Blocks.FirstBlock).Margin = new Thickness(0);
    }
}
