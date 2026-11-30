using System.Xml;
using System.Xml.Linq;

namespace NasimXray.Shared.Reports;

// Report bodies are stored as FlowDocument XAML so tables and formatting survive a save and reopen. XAML is code, not
// just data: an attribute like {x:Static ...} or an element like ObjectDataProvider can run things when it is loaded.
// Everything that is saved or opened therefore passes this whitelist first (the server on save, the client before it
// hands the text to the XAML reader), so a crafted document in the shared database can never execute anything.
public static class ReportDocumentGuard
{
    // Pictures live inside the text as base64 (see IsPictureData), so a report with pictures is large.
    public const int MaxLength = 10 * 1024 * 1024;
    // One picture's base64 text (about 1.5 MB of image) and the number of pictures one report may hold.
    public const int MaxPictureChars = 2_000_000;
    public const int MaxPictures = 30;
    private const int MaxDepth = 64;
    private const string Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    private const string PngPrefix = "data:image/png;base64,";
    private const string JpegPrefix = "data:image/jpeg;base64,";

    // Formatting/structure elements, plus Image. An image carries its own bytes in Tag as a data: URI (png or jpeg only,
    // checked by IsPictureData); it never has a Source, so opening a report can never fetch a file or a web address.
    // No other UI elements, no hyperlinks, no resources.
    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal)
    {
        "FlowDocument", "Section", "Paragraph", "Run", "Span", "Bold", "Italic", "Underline", "LineBreak",
        "List", "ListItem", "Image",
        // A Floater is a small block the text flows around (a picture with text wrapping).
        "Floater",
        "Table", "TableColumn", "TableRowGroup", "TableRow", "TableCell",
        // Property elements the XAML writer emits for tables and for underline / strikethrough.
        "Table.Columns",
        "Run.TextDecorations", "Span.TextDecorations", "Paragraph.TextDecorations", "TextDecoration",
    };

    private static readonly HashSet<string> Attributes = new(StringComparer.Ordinal)
    {
        // text
        "FontFamily", "FontSize", "FontWeight", "FontStyle", "FontStretch", "TextDecorations", "Foreground", "Background",
        "TextAlignment", "FlowDirection", "TextIndent", "LineHeight", "LineStackingStrategy", "Typography.Variants",
        "BaselineAlignment", "IsHyphenationEnabled", "IsOptimalParagraphEnabled", "Location",
        // blocks
        "Margin", "Padding", "BorderBrush", "BorderThickness", "KeepTogether", "KeepWithNext",
        "BreakPageBefore", "BreakColumnBefore", "MinOrphanLines", "MinWidowLines",
        // lists
        "MarkerStyle", "MarkerOffset", "StartIndex",
        // tables
        "Width", "CellSpacing", "ColumnSpan", "RowSpan",
        // pictures (Tag is only accepted on an Image, and only when it is picture data)
        "Height", "Stretch", "Tag",
        // text wrapping (only on a Floater, only Left / Right / Center / Stretch)
        "HorizontalAlignment",
        // document
        "PagePadding", "PageWidth", "PageHeight", "ColumnWidth", "ColumnGap",
        // xml
        "space", "lang",
    };

    // True when the text is a well-formed document that uses nothing but whitelisted formatting.
    public static bool IsSafe(string? xaml, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(xaml)) return true;
        if (xaml.Length > MaxLength)
        {
            error = "The report is too large.";
            return false;
        }

        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };
            using var reader = XmlReader.Create(new StringReader(xaml), settings);

            var depth = 0;
            var pictures = 0;
            var first = true;
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        if (first)
                        {
                            first = false;
                            if (reader.LocalName != "FlowDocument" || reader.NamespaceURI != Presentation)
                            {
                                error = "The report is not a FlowDocument.";
                                return false;
                            }
                        }

                        if (reader.NamespaceURI != Presentation || !Elements.Contains(reader.LocalName))
                        {
                            error = $"Element '{reader.Name}' is not allowed in a report.";
                            return false;
                        }

                        if (!reader.IsEmptyElement && ++depth > MaxDepth)
                        {
                            error = "The report is nested too deeply.";
                            return false;
                        }

                        if (reader.LocalName == "Image" && ++pictures > MaxPictures)
                        {
                            error = "The report has too many pictures.";
                            return false;
                        }

                        if (reader.HasAttributes)
                        {
                            var elementName = reader.LocalName;
                            while (reader.MoveToNextAttribute())
                            {
                                if (!AttributeAllowed(reader, elementName, out error)) return false;
                            }
                            reader.MoveToElement();
                        }
                        break;

                    case XmlNodeType.EndElement:
                        depth--;
                        break;

                    case XmlNodeType.CDATA:
                    case XmlNodeType.Text:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                    case XmlNodeType.XmlDeclaration:
                        break;

                    default:
                        error = "The report contains unsupported content.";
                        return false;
                }
            }

            if (first)
            {
                error = "The report is empty.";
                return false;
            }
            return true;
        }
        catch (XmlException ex)
        {
            error = "The report is not valid: " + ex.Message;
            return false;
        }
    }

    // Used by the editor before a report is saved: removes whatever the whitelist does not allow (a pasted picture, a
    // link, an unknown attribute) instead of refusing the whole report, so what is stored always passes IsSafe.
    public static string Scrub(string xaml)
    {
        var document = XDocument.Parse(xaml, LoadOptions.PreserveWhitespace);
        if (document.Root is { } root)
        {
            ScrubElement(root);
            // Past the limit the extra pictures are dropped rather than the whole report being refused.
            foreach (var extra in root.Descendants().Where(e => e.Name.LocalName == "Image").Skip(MaxPictures).ToList())
                extra.Remove();
        }
        return document.ToString(SaveOptions.DisableFormatting);
    }

    private static void ScrubElement(XElement element)
    {
        foreach (var attribute in element.Attributes().ToList())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                if (attribute.Value != Presentation && attribute.Value != XamlNs) attribute.Remove();
                continue;
            }

            var ns = attribute.Name.Namespace;
            var local = attribute.Name.LocalName;
            var inXmlNs = ns == XNamespace.Xml;
            if ((ns != XNamespace.None && !inXmlNs) || !Attributes.Contains(local) || attribute.Value.Contains('{')
                || (local == "FontFamily" && attribute.Value.IndexOfAny(UnsafeFontChars) >= 0)
                || (local == "Tag" && (element.Name.LocalName != "Image" || !IsPictureData(attribute.Value)))
                || (local == "HorizontalAlignment" && (element.Name.LocalName != "Floater" || !IsAlignmentWord(attribute.Value))))
                attribute.Remove();
        }

        foreach (var child in element.Elements().ToList())
        {
            var allowed = child.Name.Namespace == Presentation && Elements.Contains(child.Name.LocalName);
            if (allowed)
            {
                ScrubElement(child);
                // A picture without its data (or with data that is not a real PNG/JPEG) is just an empty box: drop it.
                if (child.Name.LocalName == "Image" && child.Attribute("Tag") is null) child.Remove();
            }
            else if (child.Name.Namespace == Presentation && child.Name.LocalName == "Hyperlink")
            {
                // Keep the link's text, lose the link.
                ScrubElement(child);
                child.ReplaceWith(child.Nodes());
            }
            else
            {
                child.Remove();
            }
        }
    }

    private static readonly char[] UnsafeFontChars = { ':', '/', '\\', '#', '?', '%' };

    // True for "data:image/png;base64,..." or "data:image/jpeg;base64,...": a plain base64 payload of a sane size whose
    // first bytes really are a PNG or JPEG signature. Anything else (a file path, a web address, another type) is refused.
    public static bool IsPictureData(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;

        bool png;
        string payload;
        if (value.StartsWith(PngPrefix, StringComparison.Ordinal)) { png = true; payload = value.Substring(PngPrefix.Length); }
        else if (value.StartsWith(JpegPrefix, StringComparison.Ordinal)) { png = false; payload = value.Substring(JpegPrefix.Length); }
        else return false;

        if (payload.Length < 16 || payload.Length > MaxPictureChars || payload.Length % 4 != 0) return false;

        var padding = 0;
        for (var i = 0; i < payload.Length; i++)
        {
            var c = payload[i];
            if (c == '=')
            {
                // Padding is only allowed as the last one or two characters.
                if (i < payload.Length - 2) return false;
                padding++;
            }
            else if (padding > 0 || !(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/'))
            {
                return false;
            }
        }

        byte[] head;
        try { head = Convert.FromBase64String(payload.Substring(0, 8)); }
        catch (FormatException) { return false; }

        return png
            ? head.Length >= 4 && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47
            : head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF;
    }

    private static bool AttributeAllowed(XmlReader reader, string elementName, out string error)
    {
        error = string.Empty;
        var name = reader.LocalName;
        var ns = reader.NamespaceURI;

        // Namespace declarations: only the two standard ones may appear.
        if (reader.Prefix == "xmlns" || (reader.Prefix.Length == 0 && name == "xmlns"))
        {
            if (reader.Value == Presentation || reader.Value == XamlNs) return true;
            error = "The report declares an unsupported namespace.";
            return false;
        }

        // xml:space / xml:lang are fine; x:Name, x:Class, x:Key etc. are not.
        if (ns == "http://www.w3.org/XML/1998/namespace" || ns.Length == 0)
        {
            if (!Attributes.Contains(name))
            {
                error = $"Attribute '{reader.Name}' is not allowed in a report.";
                return false;
            }

            // A '{' starts a XAML markup extension ({Binding}, {x:Static}, {x:Type} ...): never allowed.
            if (reader.Value.Contains('{'))
            {
                error = "The report contains an unsupported value.";
                return false;
            }

            // A font family may be a URL ("https://host/fonts/#Name"), which would make the PC fetch it when the report
            // opens. Only installed font names (letters, digits, spaces, commas, dashes) are accepted.
            if (name == "FontFamily" && reader.Value.IndexOfAny(UnsafeFontChars) >= 0)
            {
                error = "The report uses an unsupported font.";
                return false;
            }

            // Tag carries a picture's bytes: only on an Image, and only as genuine PNG/JPEG data.
            if (name == "Tag" && (elementName != "Image" || !IsPictureData(reader.Value)))
            {
                error = "The report contains an unsupported picture.";
                return false;
            }

            // HorizontalAlignment belongs to a Floater and is one of four plain words.
            if (name == "HorizontalAlignment" && (elementName != "Floater" || !IsAlignmentWord(reader.Value)))
            {
                error = "The report contains an unsupported alignment.";
                return false;
            }
            return true;
        }

        error = $"Attribute '{reader.Name}' is not allowed in a report.";
        return false;
    }

    private static bool IsAlignmentWord(string value) => value is "Left" or "Right" or "Center" or "Stretch";
}
