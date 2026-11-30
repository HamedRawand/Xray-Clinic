using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace NasimXray.Client.Reporting;

// Moving the selected picture with the arrow keys (click a picture to select it first):
//   a picture with text around it (wrapped):    Left / Right = the picture's side, Up / Down = to the paragraph above / below
//   a picture alone on its line:                Left / Right = 10 px sideways (indent), Up / Down = one paragraph up / down
//                                               (a caption under it travels along)
//   a picture inside a line of text:            Left / Right = one character along the line, Up / Down = start of the
//                                               paragraph above / below
// Click in the text (or press the arrow with nothing selected) to get the normal cursor keys back.
public partial class ReportEditorControl
{
    private const double MoveStep = 10;   // device-independent pixels per key press

    // True when the key was used to move the picture.
    internal bool HandlePictureArrow(KeyEventArgs e)
    {
        if (_activePicture is null || EditorBox.IsReadOnly || IsCropping) return false;
        if (Keyboard.Modifiers != ModifierKeys.None) return false;
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return false;
        MovePicture(e.Key);
        e.Handled = true;
        return true;
    }

    internal void MovePicture(Key key)
    {
        if (_activePicture is not { Parent: InlineUIContainer container } image || EditorBox.IsReadOnly) return;

        if (ReportPictures.FloaterOf(image) is { } floater) MoveWrapped(floater, image, key);
        else if (container.Parent is Paragraph { Inlines.Count: 1 } alone) MoveAlone(alone, container, key);
        else if (container.Parent is Paragraph paragraph) MoveInText(paragraph, container, key);
        else return;

        // The picture moved: show it where it is now.
        RefreshPictureHandles();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => _activePicture?.BringIntoView()));
    }

    // ---- a picture with text around it ----------------------------------------------------------------------------------

    private void MoveWrapped(Floater floater, Image image, Key key)
    {
        if (key is Key.Left or Key.Right)
        {
            ReportPictures.SetSide(floater, left: key == Key.Left);
            ReportPictures.SyncFloaterWidth(image);
            PictureResized();
            return;
        }

        if (floater.Parent is not Paragraph host) return;
        var target = NeighbourParagraph(host, down: key == Key.Down);
        if (target is null) return;
        var wasLeft = ReportPictures.IsLeft(floater);

        Edit(() =>
        {
            host.Inlines.Remove(floater);
            if (target.Inlines.FirstInline is { } first) target.Inlines.InsertBefore(first, floater);
            else target.Inlines.Add(floater);
            // The side is counted from the paragraph's own direction: set it again for the new paragraph.
            ReportPictures.SetSide(floater, wasLeft);
            ReportPictures.SyncFloaterWidth(image);
            // A paragraph that only held the picture would be left as an empty line.
            if (host.Inlines.Count == 0 && host.SiblingBlocks is { } siblings && siblings.Count > 1) siblings.Remove(host);
            var holder = (InlineUIContainer)image.Parent;
            EditorBox.Selection.Select(holder.ContentStart, holder.ContentEnd);
        });
    }

    // ---- a picture alone on its line ------------------------------------------------------------------------------------

    private void MoveAlone(Paragraph paragraph, InlineUIContainer container, Key key)
    {
        if (key is Key.Left or Key.Right)
        {
            NudgeSideways(paragraph, container, key == Key.Right);
            return;
        }

        // Up / Down: the paragraph (and its caption, if it has one) swaps places with the block above / below.
        var caption = paragraph.KeepWithNext && paragraph.NextBlock is Paragraph { FontStyle: var style } c && style == FontStyles.Italic ? c : null;
        if (BlocksOf(paragraph) is not { } siblings) return;
        Edit(() =>
        {
            if (key == Key.Up)
            {
                if (paragraph.PreviousBlock is not { } above) return;
                siblings.Remove(paragraph);
                if (caption is not null) siblings.Remove(caption);
                siblings.InsertBefore(above, paragraph);
                if (caption is not null) siblings.InsertAfter(paragraph, caption);
            }
            else
            {
                var last = (Block)(caption ?? (Block)paragraph);
                if (last.NextBlock is not { } below) return;
                siblings.Remove(paragraph);
                if (caption is not null) siblings.Remove(caption);
                siblings.InsertAfter(below, paragraph);
                if (caption is not null) siblings.InsertAfter(paragraph, caption);
            }
            EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
        });
    }

    // The picture's own line is moved sideways with the paragraph's margins; how a margin acts depends on the
    // paragraph's alignment: from the left edge (left aligned), from the right edge (right aligned), or the picture
    // slides away from the middle (centred). Margins are physical (Left is the left of the page) in every direction;
    // ToPhysical turns the paragraph's alignment into the physical side as well.
    private void NudgeSideways(Paragraph paragraph, InlineUIContainer container, bool right)
    {
        var image = (Image)container.Child;
        // A paragraph's default margin can be "Auto" (NaN); a margin with NaN parts is ignored, so write plain numbers.
        // (A paragraph's Left / Right margin are the physical sides of the page, also in a right-to-left paragraph.)
        var current = paragraph.Margin;
        var margin = new Thickness(Plain(current.Left), Plain(current.Top), Plain(current.Right), Plain(current.Bottom));
        double left = margin.Left;
        double rightMargin = margin.Right;
        var room = Math.Max(0, AvailableWidthAt(container.ContentStart) - (double.IsNaN(image.Width) ? image.ActualWidth : image.Width));
        var move = right ? MoveStep : -MoveStep;

        switch (ToPhysical(paragraph))
        {
            case HorizontalAlignment.Right:
                rightMargin = Math.Clamp(rightMargin - move, 0, Math.Max(0, room - left));
                break;
            case HorizontalAlignment.Center:
            {
                // Moving the margins by 2 x step slides a centred picture by one step.
                var shift = (left - rightMargin) / 2 + move;
                left = Math.Max(0, 2 * shift);
                rightMargin = Math.Max(0, -2 * shift);
                if (left + rightMargin > room) { var over = left + rightMargin - room; if (left > 0) left -= over; else rightMargin -= over; }
                break;
            }
            default:   // left aligned (or justified: a single picture line behaves like left)
                left = Math.Clamp(left + move, 0, Math.Max(0, room - rightMargin));
                break;
        }

        Edit(() =>
        {
            paragraph.Margin = new Thickness(left, margin.Top, rightMargin, margin.Bottom);
            EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
        });
    }

    // ---- a picture inside a line of text ------------------------------------------------------------------------------------

    private void MoveInText(Paragraph paragraph, InlineUIContainer container, Key key)
    {
        if (key is Key.Left or Key.Right)
        {
            // One character along the line: the neighbouring character jumps over the picture.
            var forward = key == Key.Right;
            var edge = forward ? container.ElementEnd : container.ElementStart;
            var direction = forward ? LogicalDirection.Forward : LogicalDirection.Backward;
            var beyond = PositionAfterOneCharacter(edge, direction);
            if (beyond is null || !ReferenceEquals(beyond.Paragraph, paragraph) || !OnlyTextBetween(edge, beyond, direction)) return;   // paragraph edge, or another object

            Edit(() =>
            {
                var range = forward ? new TextRange(container.ElementEnd, beyond) : new TextRange(beyond, container.ElementStart);
                var text = range.Text;
                if (string.IsNullOrEmpty(text)) return;
                range.Text = string.Empty;
                (forward ? container.ElementStart : container.ElementEnd).InsertTextInRun(text);
                EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
            });
            return;
        }

        var target = NeighbourParagraph(paragraph, down: key == Key.Down);
        if (target is null) return;
        Edit(() =>
        {
            paragraph.Inlines.Remove(container);
            if (target.Inlines.FirstInline is { } first) target.Inlines.InsertBefore(first, container);
            else target.Inlines.Add(container);
            EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
        });
    }

    // The next insertion position that has text between it and 'edge' (the first step often lands on an equivalent
    // position right next to the picture, with nothing in between).
    private static TextPointer? PositionAfterOneCharacter(TextPointer edge, LogicalDirection direction)
    {
        var p = edge;
        for (var step = 0; step < 3; step++)
        {
            p = p.GetNextInsertionPosition(direction);
            if (p is null) return null;
            var between = direction == LogicalDirection.Forward ? new TextRange(edge, p) : new TextRange(p, edge);
            if (between.Text.Length > 0) return p;
        }
        return null;
    }

    private static double Plain(double value) => double.IsNaN(value) ? 0 : value;

    // True when what lies between the two positions is text (not a picture or other object).
    private static bool OnlyTextBetween(TextPointer from, TextPointer to, LogicalDirection direction)
    {
        var sawText = false;
        for (var p = from; p is not null && p.CompareTo(to) != 0; p = p.GetNextContextPosition(direction))
        {
            switch (p.GetPointerContext(direction))
            {
                case TextPointerContext.EmbeddedElement: return false;
                case TextPointerContext.Text: sawText = true; break;
            }
            if (direction == LogicalDirection.Forward ? p.CompareTo(to) > 0 : p.CompareTo(to) < 0) break;
        }
        return sawText;
    }

    // The collection a block lives in (its parent's own Blocks: SiblingBlocks of a removed block is no longer that collection).
    private static BlockCollection? BlocksOf(Block block) => block.Parent switch
    {
        FlowDocument d => d.Blocks,
        Section s => s.Blocks,
        TableCell c => c.Blocks,
        ListItem li => li.Blocks,
        Floater f => f.Blocks,
        _ => null,
    };

    // The closest paragraph above / below in the same container (skipping tables and lists).
    private static Paragraph? NeighbourParagraph(Paragraph from, bool down)
    {
        for (var block = down ? from.NextBlock : from.PreviousBlock; block is not null; block = down ? block.NextBlock : block.PreviousBlock)
            if (block is Paragraph p) return p;
        return null;
    }
}
