using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;

namespace NasimXray.Client.Reporting;

// Cropping a picture: the Crop button puts a frame over the selected picture (PictureCropAdorner); the frame is dragged
// into place and Apply (or Enter) cuts the picture down to it, Cancel (or Esc) leaves the picture as it was. The cut is
// permanent (the pixels outside the frame are removed from the report), like rotating, and is not undone by Ctrl+Z.
public partial class ReportEditorControl
{
    private PictureCropAdorner? _cropAdorner;
    private AdornerLayer? _cropLayer;
    private Image? _cropImage;

    private bool IsCropping => _cropAdorner is not null;

    private void PictureCrop_Click(object sender, RoutedEventArgs e)
    {
        if (IsCropping || _activePicture is not { } image || EditorBox.IsReadOnly) return;
        if (image.ActualWidth < 40 || image.ActualHeight < 40 || image.Source is not BitmapSource) return;
        var layer = AdornerLayer.GetAdornerLayer(image);
        if (layer is null) return;

        ShowResizeHandles(null);
        _cropImage = image;
        _cropLayer = layer;
        _cropAdorner = new PictureCropAdorner(image);
        layer.Add(_cropAdorner);
        UpdatePictureTools();
        Back();
    }

    private void CropApply_Click(object sender, RoutedEventArgs e) => ApplyCrop();
    private void CropCancel_Click(object sender, RoutedEventArgs e) { CancelCrop(); Back(); }

    internal void ApplyCrop()
    {
        if (_cropAdorner is null || _cropImage is not { } image) return;
        var frame = _cropAdorner.CropRect;
        var source = image.Source as BitmapSource;
        EndCrop();
        if (source is null || image.ActualWidth < 1 || image.ActualHeight < 1) return;

        // The picture is shown at ActualWidth x ActualHeight (device-independent pixels): turn the frame into its own pixels.
        var scaleX = source.PixelWidth / image.ActualWidth;
        var scaleY = source.PixelHeight / image.ActualHeight;
        var x = Math.Clamp((int)Math.Round(frame.X * scaleX), 0, source.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Round(frame.Y * scaleY), 0, source.PixelHeight - 1);
        var w = Math.Clamp((int)Math.Round(frame.Width * scaleX), 1, source.PixelWidth - x);
        var h = Math.Clamp((int)Math.Round(frame.Height * scaleY), 1, source.PixelHeight - y);

        var cropped = ReportPictures.Crop(image, new Int32Rect(x, y, w, h));
        if (cropped is null) { ShowPictureProblem("Rte.PictureUnreadable"); return; }

        // The part that stays keeps the size it had on the page.
        var width = Math.Clamp(frame.Width, 24, AvailableWidthFor(image));
        if (!ReportPictures.Apply(image, cropped, width)) { ShowPictureProblem("Rte.PictureUnreadable"); return; }
        PictureResized();
        Back();
    }

    internal void CancelCrop()
    {
        if (IsCropping) EndCrop();
    }

    // Takes the frame away and shows the ordinary resize handles again.
    private void EndCrop()
    {
        if (_cropAdorner is not null) _cropLayer?.Remove(_cropAdorner);
        _cropAdorner = null;
        _cropLayer = null;
        _cropImage = null;
        UpdatePictureTools();
    }
}
