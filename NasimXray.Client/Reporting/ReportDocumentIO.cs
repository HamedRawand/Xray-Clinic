using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using NasimXray.Shared.Reports;
using Serilog;

namespace NasimXray.Client.Reporting;

// Turns a report body into stored text and back. Documents are saved as FlowDocument XAML (tables, fonts, colours,
// lists and spacing all survive) and are only ever read after ReportDocumentGuard has approved the text.
public static class ReportDocumentIO
{
    public const string DefaultFont = "Segoe UI";
    public const double DefaultFontSize = 14.666667; // 11 pt
    public const double ParagraphSpacing = 6;

    public static FlowDocument CreateBlank()
    {
        var doc = NewDocument();
        doc.Blocks.Add(NewParagraph());
        return doc;
    }

    public static FlowDocument NewDocument() => new()
    {
        FontFamily = new FontFamily(DefaultFont),
        FontSize = DefaultFontSize,
        PagePadding = new Thickness(0),
        // Left and justified text is set per paragraph; the document itself stays neutral.
        IsOptimalParagraphEnabled = false,
        IsHyphenationEnabled = false,
    };

    public static Paragraph NewParagraph(string? text = null, bool bold = false, double? fontSize = null)
    {
        var p = new Paragraph { Margin = new Thickness(0, 0, 0, ParagraphSpacing) };
        if (!string.IsNullOrEmpty(text))
        {
            var run = new Run(text);
            if (bold) run.FontWeight = FontWeights.Bold;
            if (fontSize is { } size) run.FontSize = size;
            p.Inlines.Add(run);
        }
        return p;
    }

    // WPF writes a picture as <Image Tag="data:..."> followed by an <Image.Source> element that cannot be read back (and
    // is not allowed in a stored report). The bytes are already in Tag, so that element is dropped here.
    public static string Serialize(FlowDocument doc)
    {
        var xaml = XamlWriter.Save(doc);
        if (!xaml.Contains("<Image", StringComparison.Ordinal) && !xaml.Contains("<InlineUIContainer", StringComparison.Ordinal)
            && !xaml.Contains("<Floater", StringComparison.Ordinal)) return xaml;

        var document = XDocument.Parse(xaml, LoadOptions.PreserveWhitespace);
        foreach (var source in document.Descendants().Where(e => e.Name.LocalName == "Image.Source").ToList())
            source.Remove();

        // Undo of a deleted picture brings back an empty placeholder (an InlineUIContainer holding a Grid) instead of the
        // picture, and such an element is not allowed in a stored report (the server would refuse the save). A container
        // that holds a picture is replaced by the picture itself; any other container is dropped.
        foreach (var container in document.Descendants().Where(e => e.Name.LocalName == "InlineUIContainer").ToList())
        {
            var picture = container.Elements().FirstOrDefault(e => e.Name.LocalName == "Image");
            if (picture is null) container.Remove();
            else container.ReplaceWith(picture);
        }

        // A Floater whose picture was deleted by hand (Delete key) leaves an empty box that pushes text aside: drop it.
        foreach (var floater in document.Descendants().Where(e => e.Name.LocalName == "Floater").ToList())
        {
            if (!floater.Descendants().Any(e => e.Name.LocalName == "Image") && string.IsNullOrWhiteSpace(floater.Value))
                floater.Remove();
        }
        return document.ToString(SaveOptions.DisableFormatting);
    }

    // Null (and the reason) when the stored text is not a document we are willing to load.
    public static FlowDocument? TryLoad(string? xaml, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(xaml)) return null;
        if (!ReportDocumentGuard.IsSafe(xaml, out var problem))
        {
            error = problem;
            Log.Warning("A report document was refused: {Reason}", problem);
            return null;
        }

        try
        {
            var document = XamlReader.Parse(xaml) as FlowDocument;
            if (document is not null) ReportPictures.Rehydrate(document, assignKeys: true);
            return document;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Log.Warning(ex, "A report document could not be read");
            return null;
        }
    }

    // A deep copy that can be paginated or printed without touching the one being edited.
    public static FlowDocument Clone(FlowDocument doc) =>
        TryLoad(Serialize(doc), out _) ?? CreateBlank();

    public static string ToPlainText(FlowDocument doc)
    {
        var text = new TextRange(doc.ContentStart, doc.ContentEnd).Text;
        return text.Replace("\r\n", "\n").Trim();
    }

    public static bool IsEmpty(FlowDocument doc) =>
        ToPlainText(doc).Length == 0 && !doc.Blocks.OfType<Table>().Any() && !ReportPictures.FindPictures(doc).Any();

    // Reports saved before the editor existed only have plain Findings and Impression text.
    public static FlowDocument FromLegacy(string? findings, string? impression, string findingsTitle, string impressionTitle)
    {
        var doc = NewDocument();
        AddSection(doc, findingsTitle, findings);
        AddSection(doc, impressionTitle, impression);
        if (doc.Blocks.Count == 0) doc.Blocks.Add(NewParagraph());
        return doc;
    }

    private static void AddSection(FlowDocument doc, string title, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var heading = NewParagraph(title, bold: true, fontSize: DefaultFontSize * 1.1);
        heading.Margin = new Thickness(0, 6, 0, 3);
        doc.Blocks.Add(heading);
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
            doc.Blocks.Add(NewParagraph(line));
    }
}
