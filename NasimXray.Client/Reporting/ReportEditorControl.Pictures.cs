using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NasimXray.Shared.Reports;

namespace NasimXray.Client.Reporting;

// Pictures in the report body: insert from a file, paste (screenshots, copied images, picture files), drag files in,
// click to select, resize, remove. The pixels are stored inside the report (see ReportPictures).
public partial class ReportEditorControl
{
    // The picture at the start of the selection (or just after the caret): what the size buttons act on.
    private Image? _activePicture;

    // ---- insert ---------------------------------------------------------------------------------------------------

    private void InsertPicture_Click(object sender, RoutedEventArgs e)
    {
        if (EditorBox.IsReadOnly) return;
        var dialog = new OpenFileDialog
        {
            Title = Res("Rte.PictureDialogTitle"),
            Filter = Res("Rte.PictureFilter") + "|" + string.Join(";", ReportPictures.Extensions.Select(x => "*" + x)),
            Multiselect = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { Back(); return; }
        InsertPictureFiles(dialog.FileNames, at: null);
    }

    private void InsertPictureFiles(IEnumerable<string> files, TextPointer? at)
    {
        var prepared = new List<PreparedPicture>();
        string? error = null;
        foreach (var file in files.Where(ReportPictures.IsPictureFile))
        {
            var picture = ReportPictures.FromFile(file, out var key);
            if (picture is null) error ??= key;
            else prepared.Add(picture);
        }

        if (error is not null) ShowPictureProblem(error);
        if (prepared.Count > 0) InsertPictures(prepared, at);
    }

    private void ShowPictureProblem(string resourceKey) =>
        MessageBox.Show(Window.GetWindow(this), Res(resourceKey), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);

    // Puts the pictures at the caret (or at 'at'), one after another, and selects the last so it can be resized at once.
    private void InsertPictures(IReadOnlyList<PreparedPicture> pictures, TextPointer? at)
    {
        if (EditorBox.IsReadOnly || pictures.Count == 0) return;
        if (ReportPictures.FindPictures(EditorBox.Document).Count() + pictures.Count > ReportDocumentGuard.MaxPictures)
        {
            ShowPictureProblem("Rte.PictureLimit");
            return;
        }

        Edit(() =>
        {
            if (at is null && !EditorBox.Selection.IsEmpty) EditorBox.Selection.Text = string.Empty;

            var position = (at ?? EditorBox.Selection.Start).GetInsertionPosition(LogicalDirection.Forward);
            var available = AvailableWidthAt(position);
            InlineUIContainer? last = null;
            foreach (var picture in pictures)
            {
                if (last is not null) position = new Run(" ", position).ElementEnd;
                var image = ReportPictures.CreateImage(picture, ReportPictures.DefaultWidth(picture, available));
                last = new InlineUIContainer(image, position);
                ReportPictures.Remember(image, assignKey: true);
                position = last.ElementEnd;
            }

            if (last is not null) EditorBox.Selection.Select(last.ContentStart, last.ContentEnd);
        });
    }

    // The room a picture has: the text column, or one column's share of it inside a table.
    private double AvailableWidthAt(TextPointer position)
    {
        var width = EffectiveLayout.ContentWidth;
        if (TableOps.FindCell(position) is { } cell && TableOps.GetTable(cell) is { } table)
            width = width / Math.Max(1, table.Columns.Count) - 14;
        return Math.Max(60, width);
    }

    // ---- paste and drag ---------------------------------------------------------------------------------------------

    // True when the clipboard holds words (an image copied from a web page or Word often carries empty or object-marker text).
    private static bool HasRealText(IDataObject data)
    {
        foreach (var format in new[] { DataFormats.UnicodeText, DataFormats.Text })
        {
            if (data.GetDataPresent(format) && data.GetData(format) is string text
                && text.Any(c => !char.IsWhiteSpace(c) && c != '￼'))
                return true;
        }
        return false;
    }

    // Pictures on the clipboard: picture files copied in Explorer, a PNG (keeps transparency), or a plain bitmap.
    private List<PreparedPicture>? PicturesFromClipboard(IDataObject data, out string? errorKey)
    {
        errorKey = null;
        var result = new List<PreparedPicture>();
        try
        {
            if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
            {
                foreach (var file in files.Where(ReportPictures.IsPictureFile))
                {
                    var picture = ReportPictures.FromFile(file, out var key);
                    if (picture is null) errorKey ??= key;
                    else result.Add(picture);
                }
                if (result.Count > 0 || errorKey is not null) return result;
            }

            if (data.GetDataPresent("PNG") && data.GetData("PNG") is MemoryStream png)
            {
                var picture = ReportPictures.FromBytes(png.ToArray(), out errorKey);
                if (picture is not null) { result.Add(picture); return result; }
            }

            if (data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is System.Windows.Media.Imaging.BitmapSource bitmap)
            {
                var picture = ReportPictures.FromBitmap(bitmap, preferPng: true, orientation: 1, out errorKey);
                if (picture is not null) { result.Add(picture); return result; }
            }
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Could not read a picture from the clipboard");
            errorKey = "Rte.PictureUnreadable";
        }
        return errorKey is null ? null : result;
    }

    private void Editor_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (EditorBox.IsReadOnly || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Any(ReportPictures.IsPictureFile))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private void Editor_PreviewDrop(object sender, DragEventArgs e)
    {
        if (EditorBox.IsReadOnly || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || !files.Any(ReportPictures.IsPictureFile)) return;

        e.Handled = true;
        var at = EditorBox.GetPositionFromPoint(e.GetPosition(EditorBox), true);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => InsertPictureFiles(files, at)));
    }

    // ---- selecting and resizing -------------------------------------------------------------------------------------

    // A click on a picture selects it (the text box would otherwise only move the caret next to it).
    private void Editor_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ImageFrom(e.OriginalSource) is not { Parent: InlineUIContainer container } image || !ReportPictures.IsReportPicture(image)) return;
        EditorBox.Focus();
        EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
        e.Handled = true;
    }

    private static Image? ImageFrom(object? source)
    {
        var node = source as DependencyObject;
        while (node is not null)
        {
            if (node is Image image) return image;
            if (node is RichTextBox) return null;
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    // The picture when the selection is exactly one picture and nothing else (a selected picture is an embedded object
    // between two element boundaries; the selection's own start/end may sit on either side of those boundaries).
    private static Image? SelectedPicture(TextSelection selection)
    {
        Image? found = null;
        for (var p = selection.Start; p is not null && p.CompareTo(selection.End) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            switch (p.GetPointerContext(LogicalDirection.Forward))
            {
                case TextPointerContext.EmbeddedElement:
                    if (found is not null || p.GetAdjacentElement(LogicalDirection.Forward) is not Image image) return null;
                    found = image;
                    break;
                case TextPointerContext.Text:
                    return null;
            }
        }
        return found;
    }

    // Called from UpdateToolbar: the size buttons are live only while a picture is selected.
    private void UpdatePictureTools()
    {
        _activePicture = SelectedPicture(EditorBox.Selection) is { } image && ReportPictures.IsReportPicture(image) ? image : null;
        // Selecting something else (or a finalized report) ends cropping.
        if (IsCropping && (EditorBox.IsReadOnly || !ReferenceEquals(_activePicture, _cropImage)))
        {
            _cropLayer?.Remove(_cropAdorner!);
            _cropAdorner = null; _cropLayer = null; _cropImage = null;
        }

        var cropping = IsCropping;
        var canEdit = _activePicture is not null && !EditorBox.IsReadOnly;
        PictureSizePanel.IsEnabled = canEdit && !cropping;
        PictureFormatPanel.IsEnabled = canEdit && !cropping;
        PictureAdjustPanel.IsEnabled = canEdit;
        AdjustToolsPanel.IsEnabled = !cropping;
        CropButton.Visibility = cropping ? Visibility.Collapsed : Visibility.Visible;
        CropApplyButton.Visibility = cropping ? Visibility.Visible : Visibility.Collapsed;
        CropCancelButton.Visibility = cropping ? Visibility.Visible : Visibility.Collapsed;
        ShowResizeHandles(EditorBox.IsReadOnly || cropping ? null : _activePicture);
    }

    // The frame with corner handles over the selected picture (dragging a corner resizes it).
    private PictureResizeAdorner? _resizeAdorner;
    private AdornerLayer? _resizeLayer;

    private void ShowResizeHandles(Image? image)
    {
        if (_resizeAdorner is not null)
        {
            // Keep the handles (and an ongoing drag) when the same picture is still selected.
            if (image is not null && ReferenceEquals(_resizeAdorner.AdornedElement, image)) return;
            _resizeLayer?.Remove(_resizeAdorner);
            _resizeAdorner = null;
            _resizeLayer = null;
        }

        if (image is null) return;
        var layer = AdornerLayer.GetAdornerLayer(image);
        if (layer is null) return;
        _resizeAdorner = new PictureResizeAdorner(image, () => AvailableWidthFor(image), PictureResized);
        _resizeLayer = layer;
        layer.Add(_resizeAdorner);
    }

    // A size change is a property of the picture, not an edit of the text, so the editor is told by hand.
    private void PictureResized()
    {
        if (_activePicture is { } active)
        {
            ReportPictures.SyncFloaterWidth(active);
            ReportPictures.Remember(active, assignKey: false);   // the remembered width follows
        }
        ContentChanged?.Invoke(this, EventArgs.Empty);
        SchedulePageCount();
    }

    private double AvailableWidthFor(Image image)
    {
        var width = image.Parent is InlineUIContainer container ? AvailableWidthAt(container.ContentStart) : EffectiveLayout.ContentWidth;
        return ReportPictures.FloaterOf(image) is null ? width : width * ReportPictures.WrapMaxShare;
    }

    private void PictureWidth_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { } image || sender is not FrameworkElement { Tag: string tag }) return;
        SetPictureWidth(image, AvailableWidthFor(image) * double.Parse(tag, CultureInfo.InvariantCulture));
    }

    private void PictureScale_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { } image || sender is not FrameworkElement { Tag: string tag }) return;
        var current = double.IsNaN(image.Width) ? image.ActualWidth : image.Width;
        SetPictureWidth(image, current * double.Parse(tag, CultureInfo.InvariantCulture));
    }

    private void SetPictureWidth(Image image, double width)
    {
        if (EditorBox.IsReadOnly) return;
        image.Width = Math.Clamp(width, 24, AvailableWidthFor(image));
        PictureResized();
        Back();
    }

    // ---- position and format ------------------------------------------------------------------------------------------
    // Left / centre / right are the ordinary alignment buttons (they act on the picture's paragraph).

    private void PictureOwnLine_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { Parent: InlineUIContainer container } image) return;
        Edit(() =>
        {
            // A picture with text around it first goes back in line, then onto its own line.
            if (ReportPictures.FloaterOf(image) is { } floater) container = UnwrapPicture(floater, image);
            MakeOwnLine(container);
            EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
        });
        RefreshPictureHandles();
    }

    // ---- text wrapping ------------------------------------------------------------------------------------------------

    // Tag "L" / "R": text flows around the picture, picture at the left / right. "N": back in line with the text.
    private void PictureWrap_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { Parent: InlineUIContainer container } image || sender is not FrameworkElement { Tag: string tag } || EditorBox.IsReadOnly) return;
        var floater = ReportPictures.FloaterOf(image);

        if (tag == "N")
        {
            if (floater is null) return;
            Edit(() =>
            {
                var holder = UnwrapPicture(floater, image);
                EditorBox.Selection.Select(holder.ContentStart, holder.ContentEnd);
            });
        }
        else
        {
            var left = tag == "L";
            if (floater is not null)
            {
                // Already wrapped: only the side changes (a property, not a structural edit).
                ReportPictures.SetSide(floater, left);
                ReportPictures.SyncFloaterWidth(image);
                PictureResized();
                Back();
                return;
            }

            if (TableOps.FindCell(container.ContentStart) is not null) { Cannot("Rte.WrapNotInTable"); return; }
            Edit(() =>
            {
                var holder = WrapPicture(container, image, left);
                EditorBox.Selection.Select(holder.ContentStart, holder.ContentEnd);
            });
        }
        RefreshPictureHandles();
    }

    // Moves an inline picture into a Floater anchored where the picture was (or at the start of the next paragraph when the
    // picture had a line to itself, so the text below flows around it). Returns the holder of the picture inside the Floater.
    private InlineUIContainer WrapPicture(InlineUIContainer container, Image image, bool left)
    {
        var width = double.IsNaN(image.Width) ? image.ActualWidth : image.Width;
        width = Math.Min(width, AvailableWidthAt(container.ContentStart) * ReportPictures.WrapMaxShare);

        var paragraph = container.ContentStart.Paragraph;
        container.Child = null;                       // free the Image so it can move
        image.Width = Math.Max(24, width);
        var holder = new InlineUIContainer(image);
        var floater = ReportPictures.CreateFloater(holder, left);
        ReportPictures.SyncFloaterWidth(image);

        if (paragraph is not null && paragraph.Inlines.Count == 1 && ReferenceEquals(paragraph.Inlines.FirstInline, container))
        {
            // The picture was alone on its line: the text that follows should wrap around it. A caption written
            // under the picture (see PictureCaption_Click) goes into the Floater with it.
            var caption = paragraph.KeepWithNext && paragraph.NextBlock is Paragraph { FontStyle: var style } c && style == FontStyles.Italic ? c : null;
            var anchor = (Block)(caption ?? (Block)paragraph);
            if (anchor.NextBlock is not Paragraph next)
            {
                next = new Paragraph();
                anchor.SiblingBlocks.InsertAfter(anchor, next);
            }
            if (caption is not null)
            {
                caption.SiblingBlocks.Remove(caption);
                floater.Blocks.Add(caption);
            }
            paragraph.KeepWithNext = false;
            if (next.Inlines.FirstInline is { } first) next.Inlines.InsertBefore(first, floater);
            else next.Inlines.Add(floater);
            paragraph.SiblingBlocks.Remove(paragraph);
        }
        else
        {
            container.SiblingInlines.InsertBefore(container, floater);
            container.SiblingInlines.Remove(container);
        }
        ReportPictures.SetSide(floater, left);   // now that the paragraph's direction is known
        ReportPictures.SyncFloaterWidth(image);
        ReportPictures.Remember(image, assignKey: true);
        return holder;
    }

    // Takes the picture out of its Floater and puts it back inline where the Floater was (a caption goes below it).
    private static InlineUIContainer UnwrapPicture(Floater floater, Image image)
    {
        var pictureHolder = (InlineUIContainer)image.Parent;
        var picturePara = (Paragraph)pictureHolder.Parent;
        pictureHolder.Child = null;

        var holder = new InlineUIContainer(image);
        var others = floater.Blocks.Where(b => !ReferenceEquals(b, picturePara)).ToList();
        var host = floater.Parent as Paragraph;

        floater.SiblingInlines.InsertBefore(floater, holder);
        floater.SiblingInlines.Remove(floater);

        if (host is not null)
        {
            Block anchor = host;
            foreach (var block in others)
            {
                floater.Blocks.Remove(block);
                host.SiblingBlocks.InsertAfter(anchor, block);
                anchor = block;
            }
        }
        ReportPictures.Remember(image, assignKey: true);
        return holder;
    }

    // A caption: a small italic paragraph right under the picture (the picture goes on its own line first), selected so it is typed over.
    private void PictureCaption_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { Parent: InlineUIContainer container }) return;
        Edit(() =>
        {
            MakeOwnLine(container);
            if (container.ContentStart.Paragraph is not { } picturePara) return;

            var text = new Run(Res("Rte.PictureCaptionText"));
            var caption = new Paragraph(text)
            {
                TextAlignment = picturePara.TextAlignment,
                FlowDirection = picturePara.FlowDirection,
                FontStyle = FontStyles.Italic,
                FontSize = Math.Max(8, picturePara.FontSize * 0.9),
                Margin = new Thickness(0, 2, 0, 8),
            };
            picturePara.KeepWithNext = true;   // the caption never ends up alone on the next page
            picturePara.SiblingBlocks.InsertAfter(picturePara, caption);
            EditorBox.Selection.Select(text.ContentStart, text.ContentEnd);
        });
        RefreshPictureHandles();
    }

    // Splits the paragraph around the picture so that the picture is alone on its line.
    private static void MakeOwnLine(InlineUIContainer container)
    {
        if (HasContentNextTo(container, LogicalDirection.Backward)) container.ElementStart.InsertParagraphBreak();
        if (HasContentNextTo(container, LogicalDirection.Forward)) container.ElementEnd.InsertParagraphBreak();
    }

    // Text or another object between the picture and the edge of its paragraph?
    private static bool HasContentNextTo(InlineUIContainer container, LogicalDirection direction)
    {
        var p = direction == LogicalDirection.Backward ? container.ElementStart : container.ElementEnd;
        while (p is not null)
        {
            switch (p.GetPointerContext(direction))
            {
                case TextPointerContext.Text:
                case TextPointerContext.EmbeddedElement:
                    return true;
                case TextPointerContext.None:
                    return false;
                default:   // the edge of an element: of the paragraph (nothing there) or of a Run / Span inside it (look further)
                    if (p.GetAdjacentElement(direction) is Paragraph) return false;
                    break;
            }
            p = p.GetNextContextPosition(direction);
        }
        return false;
    }

    // Turns or mirrors the pixels (X-ray films are often scanned sideways). Like resizing this is a property of the
    // picture, not a text edit, so Ctrl+Z does not undo it (turn it back with the opposite button).
    private void PictureTransform_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { } image || sender is not FrameworkElement { Tag: string tag } || EditorBox.IsReadOnly) return;
        var (turns, mirror) = tag switch { "L" => (3, false), "R" => (1, false), _ => (0, true) };

        var picture = ReportPictures.Transform(image, turns, mirror);
        if (picture is null) { ShowPictureProblem("Rte.PictureUnreadable"); return; }

        // A quarter turn swaps the proportions: keep the picture's area on the page about the same.
        var width = double.IsNaN(image.Width) ? image.ActualWidth : image.Width;
        if (turns is 1 or 3) width = image.ActualHeight > 0 ? image.ActualHeight : width;
        width = Math.Clamp(width, 24, AvailableWidthFor(image));

        if (!ReportPictures.Apply(image, picture, width)) { ShowPictureProblem("Rte.PictureUnreadable"); return; }
        PictureResized();
        Back();
    }

    private void PictureReset_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { } image || image.Source is not System.Windows.Media.Imaging.BitmapSource { PixelWidth: > 0 } source) return;
        SetPictureWidth(image, Math.Max(40, source.PixelWidth * 96.0 / 150.0));
    }

    // Undo / Redo give back an empty placeholder where a picture was removed or inserted. The picture is put back
    // (ReportPictures.Repair), but that repair is itself an edit and lands on top of the undo stack. So that Ctrl+Z does
    // not just undo the repair (and bring the placeholder back), an Undo that pops the repair goes on to undo one more
    // step: every Ctrl+Z still reverts exactly one real step. (A repair clears the redo stack: after undoing a wrap or a
    // deletion that touched a picture, Ctrl+Y is not available.)
    private bool _repairing;       // the repair itself is changing the document
    private bool _repairOnTop;     // the newest undo step is a repair

    private void TrackPictureUndo(UndoAction action)
    {
        if (_repairing || EditorBox.IsReadOnly) return;

        if (action == UndoAction.Undo && _repairOnTop)
        {
            _repairOnTop = false;
            // Not inside this change notification: undo the step below the repair once this Undo has finished.
            Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => { if (EditorBox.CanUndo) EditorBox.Undo(); }));
            return;
        }

        if (action is UndoAction.Undo or UndoAction.Redo)
        {
            _repairing = true;
            try
            {
                if (ReportPictures.Repair(EditorBox.Document) > 0)
                {
                    _repairOnTop = true;
                    RefreshPictureHandles();
                }
            }
            finally { _repairing = false; }
        }
        else
        {
            _repairOnTop = false;   // a real edit now sits on top
        }
    }

    // After the picture moved in the tree the old handles may sit on a stale visual: drop them and show them again once laid out.
    private void RefreshPictureHandles()
    {
        ShowResizeHandles(null);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdatePictureTools));
    }

    private void PictureRemove_Click(object sender, RoutedEventArgs e)
    {
        if (_activePicture is not { Parent: InlineUIContainer container } image || EditorBox.IsReadOnly) return;
        // A picture with text around it is removed together with its Floater and caption (otherwise an empty box would stay).
        if (ReportPictures.FloaterOf(image) is { } floater)
            EditorBox.Selection.Select(floater.ElementStart, floater.ElementEnd);
        else
            EditorBox.Selection.Select(container.ContentStart, container.ContentEnd);
        EditingCommands.Delete.Execute(null, EditorBox);
        Back();
    }
}
