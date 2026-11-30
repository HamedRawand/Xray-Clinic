using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// The frame and four corner handles drawn over the selected picture. Dragging a handle resizes the picture while keeping
// its proportions (a corner dragged away from the picture makes it larger, towards it smaller).
public sealed class PictureResizeAdorner : Adorner
{
    public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    private const double HandleSize = 11;
    private const double MinSize = 24;

    private readonly Image _image;
    private readonly Func<double> _maxWidth;
    private readonly Action _resized;
    private readonly Border[] _handles = new Border[4];
    private readonly Brush _accent;

    private Corner? _dragging;
    private Point _startPoint;
    private double _startWidth;
    private double _startHeight;
    private Vector _unitX;
    private Vector _unitY;

    // maxWidth: the room the picture has. resized: called after every size change (so the report is marked as edited).
    public PictureResizeAdorner(Image image, Func<double> maxWidth, Action resized) : base(image)
    {
        _image = image;
        _maxWidth = maxWidth;
        _resized = resized;
        _accent = Application.Current?.TryFindResource("AccentBrush") as Brush ?? Brushes.RoyalBlue;
        SnapsToDevicePixels = true;

        foreach (var corner in Enum.GetValues<Corner>())
        {
            var handle = new Border
            {
                Width = HandleSize,
                Height = HandleSize,
                Background = Brushes.White,
                BorderBrush = _accent,
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(2),
                Cursor = corner is Corner.TopLeft or Corner.BottomRight ? Cursors.SizeNWSE : Cursors.SizeNESW,
                Tag = corner,
            };
            handle.MouseLeftButtonDown += Handle_MouseLeftButtonDown;
            handle.MouseMove += Handle_MouseMove;
            handle.MouseLeftButtonUp += Handle_MouseLeftButtonUp;
            handle.LostMouseCapture += (_, _) => _dragging = null;
            _handles[(int)corner] = handle;
            AddVisualChild(handle);
        }
    }

    public bool IsDragging => _dragging is not null;

    protected override int VisualChildrenCount => _handles.Length;
    protected override Visual GetVisualChild(int index) => _handles[index];

    protected override Size MeasureOverride(Size constraint)
    {
        foreach (var handle in _handles) handle.Measure(new Size(HandleSize, HandleSize));
        return _image.RenderSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var w = _image.RenderSize.Width;
        var h = _image.RenderSize.Height;
        var half = HandleSize / 2;
        _handles[(int)Corner.TopLeft].Arrange(new Rect(-half, -half, HandleSize, HandleSize));
        _handles[(int)Corner.TopRight].Arrange(new Rect(w - half, -half, HandleSize, HandleSize));
        _handles[(int)Corner.BottomLeft].Arrange(new Rect(-half, h - half, HandleSize, HandleSize));
        _handles[(int)Corner.BottomRight].Arrange(new Rect(w - half, h - half, HandleSize, HandleSize));
        return _image.RenderSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var frame = new Pen(_accent, 1.5);
        frame.Freeze();
        drawingContext.DrawRectangle(null, frame, new Rect(0, 0, _image.RenderSize.Width, _image.RenderSize.Height));
    }

    // ---- dragging (the mouse positions are window coordinates, so the handle moving with the picture cannot upset them) ----

    private void Handle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { Tag: Corner corner } handle || Window.GetWindow(_image) is not { } window) return;
        if (!BeginDrag(corner, e.GetPosition(window))) return;
        handle.CaptureMouse();
        e.Handled = true;
    }

    private void Handle_MouseMove(object sender, MouseEventArgs e)
    {
        if (!IsDragging || Window.GetWindow(_image) is not { } window) return;
        if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
        DragTo(e.GetPosition(window));
        e.Handled = true;
    }

    private void Handle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!IsDragging) return;
        EndDrag();
        (sender as UIElement)?.ReleaseMouseCapture();
        e.Handled = true;
    }

    internal bool BeginDrag(Corner corner, Point windowPoint)
    {
        if (Window.GetWindow(_image) is not { } window || _image.ActualWidth < 1 || _image.ActualHeight < 1) return false;

        // How far one unit inside the picture is on the window: carries the zoom, and the mirroring of a right-to-left page.
        var toWindow = _image.TransformToAncestor(window);
        var origin = toWindow.Transform(new Point(0, 0));
        _unitX = toWindow.Transform(new Point(1, 0)) - origin;
        _unitY = toWindow.Transform(new Point(0, 1)) - origin;
        if (Math.Abs(_unitX.X) < 1e-6 || Math.Abs(_unitY.Y) < 1e-6) return false;

        _dragging = corner;
        _startPoint = windowPoint;
        _startWidth = double.IsNaN(_image.Width) ? _image.ActualWidth : _image.Width;
        // The picture's own proportions (the displayed size may lag one layout pass behind a change just made).
        _startHeight = _image.Source is System.Windows.Media.Imaging.BitmapSource { PixelHeight: > 0 } source
            ? _startWidth * source.PixelHeight / source.PixelWidth
            : _startWidth * _image.ActualHeight / _image.ActualWidth;
        return true;
    }

    internal void DragTo(Point windowPoint)
    {
        if (_dragging is not { } corner) return;

        // Movement in the picture's own units; a left or top handle grows the picture when it moves away from it.
        var dx = (windowPoint.X - _startPoint.X) / _unitX.X;
        var dy = (windowPoint.Y - _startPoint.Y) / _unitY.Y;
        var signX = corner is Corner.TopRight or Corner.BottomRight ? 1 : -1;
        var signY = corner is Corner.BottomLeft or Corner.BottomRight ? 1 : -1;
        var aspect = _startWidth / _startHeight;

        var width = _startWidth + signX * dx + signY * dy * aspect;
        width = Math.Clamp(width, MinSize, Math.Max(MinSize, _maxWidth()));
        if (Math.Abs(width - _image.Width) < 0.5) return;

        _image.Width = width;
        _resized();
    }

    internal void EndDrag() => _dragging = null;
}
