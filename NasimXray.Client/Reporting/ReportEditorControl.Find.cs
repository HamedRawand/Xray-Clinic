using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace NasimXray.Client.Reporting;

// Find and replace. The document text is flattened into one string (with a mapping back to text positions) so a match
// can span differently formatted runs, e.g. a word that is half bold.
public partial class ReportEditorControl
{
    private const char ParagraphMark = '\u0001';

    private sealed class Segment
    {
        public required TextPointer Start { get; init; }
        public required int Global { get; init; }
        public required int Length { get; init; }
    }

    private sealed class FlatText
    {
        public required string Text { get; init; }
        public required List<Segment> Segments { get; init; }

        // Document position -> index in Text.
        public int IndexOf(TextPointer pointer)
        {
            foreach (var seg in Segments)
            {
                if (pointer.CompareTo(seg.Start) < 0) return seg.Global;
                var offset = seg.Start.GetOffsetToPosition(pointer);
                if (offset >= 0 && offset <= seg.Length) return seg.Global + offset;
            }
            return Text.Length;
        }

        // Index in Text -> document position (the position just before that character).
        public TextPointer? PointerAt(int index)
        {
            foreach (var seg in Segments)
                if (index >= seg.Global && index <= seg.Global + seg.Length)
                    return seg.Start.GetPositionAtOffset(index - seg.Global);
            return null;
        }

        // The position just after the character at index (a match ends there).
        public TextPointer? PointerAfter(int lastCharIndex) =>
            PointerAt(lastCharIndex) is { } p ? p.GetPositionAtOffset(1) : null;
    }

    private FlatText Flatten()
    {
        var builder = new StringBuilder();
        var segments = new List<Segment>();
        var doc = EditorBox.Document;

        Paragraph? lastParagraph = null;
        for (var p = doc.ContentStart; p != null && p.CompareTo(doc.ContentEnd) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            if (p.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text) continue;

            var paragraph = p.Paragraph;
            if (!ReferenceEquals(paragraph, lastParagraph) && builder.Length > 0) builder.Append(ParagraphMark);
            lastParagraph = paragraph;

            var text = p.GetTextInRun(LogicalDirection.Forward);
            if (text.Length == 0) continue;
            segments.Add(new Segment { Start = p, Global = builder.Length, Length = text.Length });
            builder.Append(text);
        }
        return new FlatText { Text = builder.ToString(), Segments = segments };
    }

    private StringComparison Comparison => MatchCaseCheck.IsChecked == true ? StringComparison.CurrentCulture : StringComparison.CurrentCultureIgnoreCase;

    private void OpenFind(bool replace)
    {
        FindBar.Visibility = Visibility.Visible;
        var readOnly = EditorBox.IsReadOnly;
        ReplaceBox.IsEnabled = !readOnly;
        ReplaceButton.IsEnabled = !readOnly;
        ReplaceAllButton.IsEnabled = !readOnly;

        var selected = EditorBox.Selection.Text;
        if (!string.IsNullOrEmpty(selected) && !selected.Contains('\n') && !selected.Contains('\r') && selected.Length < 100)
            FindBox.Text = selected;

        FindStatus.Text = string.Empty;
        (replace && !readOnly ? ReplaceBox : FindBox).Focus();
        FindBox.SelectAll();
    }

    private void CloseFind()
    {
        FindBar.Visibility = Visibility.Collapsed;
        EditorBox.Focus();
    }

    private void CloseFind_Click(object sender, RoutedEventArgs e) => CloseFind();

    private void FindBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        FindNext(backwards: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        e.Handled = true;
    }

    private void FindNext_Click(object sender, RoutedEventArgs e) => FindNext(backwards: false);

    private bool FindNext(bool backwards)
    {
        var needle = FindBox.Text;
        if (string.IsNullOrEmpty(needle)) return false;

        var flat = Flatten();
        var selection = EditorBox.Selection;
        int index;
        var wrapped = false;

        if (!backwards)
        {
            var from = flat.IndexOf(selection.End);
            index = flat.Text.IndexOf(needle, Math.Min(from, flat.Text.Length), Comparison);
            if (index < 0 && from > 0) { index = flat.Text.IndexOf(needle, 0, Comparison); wrapped = index >= 0; }
        }
        else
        {
            var from = flat.IndexOf(selection.Start) - 1;
            index = from >= 0 ? flat.Text.LastIndexOf(needle, Math.Min(from + needle.Length - 1, flat.Text.Length - 1), Comparison) : -1;
            if (index < 0) { index = flat.Text.LastIndexOf(needle, Comparison); wrapped = index >= 0; }
        }

        if (index < 0)
        {
            FindStatus.Text = Res("Rte.NotFound");
            return false;
        }

        var start = flat.PointerAt(index);
        var end = flat.PointerAfter(index + needle.Length - 1);
        if (start is null || end is null)
        {
            FindStatus.Text = Res("Rte.NotFound");
            return false;
        }

        EditorBox.IsInactiveSelectionHighlightEnabled = true; // keep the match visible while the cursor stays in the find box
        EditorBox.Selection.Select(start, end);
        start.Paragraph?.BringIntoView();
        FindStatus.Text = wrapped ? Res("Rte.WrappedAround") : string.Empty;
        return true;
    }

    private void Replace_Click(object sender, RoutedEventArgs e)
    {
        if (EditorBox.IsReadOnly || string.IsNullOrEmpty(FindBox.Text)) return;

        var selected = EditorBox.Selection.Text;
        if (string.Equals(selected, FindBox.Text, Comparison))
        {
            EditorBox.BeginChange();
            try { EditorBox.Selection.Text = ReplaceBox.Text; }
            finally { EditorBox.EndChange(); }
        }
        FindNext(backwards: false);
    }

    private void ReplaceAll_Click(object sender, RoutedEventArgs e)
    {
        var needle = FindBox.Text;
        if (EditorBox.IsReadOnly || string.IsNullOrEmpty(needle)) return;

        var flat = Flatten();
        var ranges = new List<TextRange>();
        var at = 0;
        while (at <= flat.Text.Length - needle.Length)
        {
            var index = flat.Text.IndexOf(needle, at, Comparison);
            if (index < 0) break;
            if (flat.PointerAt(index) is { } start && flat.PointerAfter(index + needle.Length - 1) is { } end)
                ranges.Add(new TextRange(start, end));
            at = index + needle.Length;
        }

        if (ranges.Count == 0)
        {
            FindStatus.Text = Res("Rte.NotFound");
            return;
        }

        // Last match first, so earlier positions stay valid while the text changes length.
        EditorBox.BeginChange();
        try
        {
            for (var i = ranges.Count - 1; i >= 0; i--)
                ranges[i].Text = ReplaceBox.Text;
        }
        finally { EditorBox.EndChange(); }

        FindStatus.Text = string.Format(CultureInfo.InvariantCulture, Res("Rte.ReplacedCount"), ranges.Count);
    }
}
