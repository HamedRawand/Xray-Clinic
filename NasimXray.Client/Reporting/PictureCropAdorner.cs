using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// The crop frame over a picture: everything outside the frame is dimmed; drag a corner or an edge to change the frame,
// drag inside it to move it. The frame is kept in the picture's own units (device-independent pixels, 0..width / 0..height).
public sealed class PictureCropAdorner : Adorner
{
    private enum Part { None, Move, Left, Top, Right, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

    private const double Grab = 9;        // how close to an edge counts as grabbing it
    private const double MinSide = 16;    // smallest frame
    private const double HandleSize = 9;

    private readonly Image _image;
    private readonly Brush _accent;
    private readonly Brush _dim = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));

    private Rect _crop;
    private Part _dragging;
    private Point _startPoint;
    private Rect _startCrop;

    public PictureCropAdorner(Image image) : base(image)
    {
        _image = image;
        _accent = Application.Current?.TryFindResource("AccentBrush") as Brush ?? Brushes.RoyalBlue;
        _dim.Freeze();
        SnapsToDevicePixels = true;
        Focusable = false;

        // Start with a frame a little inside the picture, so that it is visible at once.
        var w = image.ActualWidth; var h = image.ActualHeight;
        _crop = new Rect(w * 0.08, h * 0.08, Math.Max(MinSide, w * 0.84), Math.Max(MinSide, h * 0.84));
    }

    // The frame in the picture's own units.
    public Rect CropRect => _crop;

    public bool IsDragging => _dragging != Part.None;

    protected override Size MeasureOverride(Size constraint) => _image.RenderSize;
    protected override Size ArrangeOverride(Size finalSize) => _image.RenderSize;

    protected override void OnRender(DrawingContext dc)
    {
        var w = _image.RenderSize.Width; var h = _image.RenderSize.Height;
        // A transparent full-size rectangle so that every click on the picture reaches this adorner.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        dc.DrawRectangle(_dim, null, new Rect(0, 0, w, _crop.Top));
        dc.DrawRectangle(_dim, null, new Rect(0, _crop.Bottom, w, Math.Max(0, h - _crop.Bottom)));
        dc.DrawRectangle(_dim, null, new Rect(0, _crop.Top, _crop.Left, _crop.Height));
        dc.DrawRectangle(_dim, null, new Rect(_crop.Right, _crop.Top, Math.Max(0, w - _crop.Right), _crop.Height));

        var frame = new Pen(Brushes.White, 1.5); frame.Freeze();
        var accent = new Pen(_accent, 1) { DashStyle = DashStyles.Dash }; accent.Freeze();
        dc.DrawRectangle(null, frame, _crop);
        dc.DrawRectangle(null, accent, _crop);

        // Rule-of-thirds guides help to place the frame.
        var guide = new Pen(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)), 1); guide.Freeze();
        for (var i = 1; i <= 2; i++)
        {
            dc.DrawLine(guide, new Point(_crop.Left + _crop.Width * i / 3, _crop.Top), new Point(_crop.Left + _crop.Width * i / 3, _crop.Bottom));
            dc.DrawLine(guide, new Point(_crop.Left, _crop.Top + _crop.Height * i / 3), new Point(_crop.Right, _crop.Top + _crop.Height * i / 3));
        }

        var handlePen = new Pen(_accent, 1.5); handlePen.Freeze();
        foreach (var p in new[]
        {
            new Point(_crop.Left, _crop.Top), new Point(_crop.Right, _crop.Top), new Point(_crop.Left, _crop.Bottom), new Point(_crop.Right, _crop.Bottom),
            new Point(_crop.Left + _crop.Width / 2, _crop.Top), new Point(_crop.Left + _crop.Width / 2, _crop.Bottom),
            new Point(_crop.Left, _crop.Top + _crop.Height / 2), new Point(_crop.Right, _crop.Top + _crop.Height / 2),
        })
            dc.DrawRectangle(Brushes.White, handlePen, new Rect(p.X - HandleSize / 2, p.Y - HandleSize / 2, HandleSize, HandleSize));
    }

    // ---- mouse ---------------------------------------------------------------------------------------------------------

    private Part HitPart(Point p)
    {
        var nearLeft = Math.Abs(p.X - _crop.Left) <= Grab;
        var nearRight = Math.Abs(p.X - _crop.Right) <= Grab;
        var nearTop = Math.Abs(p.Y - _crop.Top) <= Grab;
        var nearBottom = Math.Abs(p.Y - _crop.Bottom) <= Grab;
        var withinX = p.X >= _crop.Left - Grab && p.X <= _crop.Right + Grab;
        var withinY = p.Y >= _crop.Top - Grab && p.Y <= _crop.Bottom + Grab;

        if (nearLeft && nearTop && withinX && withinY) return Part.TopLeft;
        if (nearRight && nearTop && withinX && withinY) return Part.TopRight;
        if (nearLeft && nearBottom && withinX && withinY) return Part.BottomLeft;
        if (nearRight && nearBottom && withinX && withinY) return Part.BottomRight;
        if (nearLeft && withinY) return Part.Left;
        if (nearRight && withinY) return Part.Right;
        if (nearTop && withinX) return Part.Top;
        if (nearBottom && withinX) return Part.Bottom;
        return _crop.Contains(p) ? Part.Move : Part.None;
    }

    private static Cursor CursorFor(Part part) => part switch
    {
        Part.Move => Cursors.SizeAll,
        Part.Left or Part.Right => Cursors.SizeWE,
        Part.Top or Part.Bottom => Cursors.SizeNS,
        Part.TopLeft or Part.BottomRight => Cursors.SizeNWSE,
        Part.TopRight or Part.BottomLeft => Cursors.SizeNESW,
        _ => Cursors.Arrow,
    };

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        BeginDrag(e.GetPosition(this));
        if (_dragging != Part.None) CaptureMouse();
        e.Handled = true;   // clicks on the picture never reach the text editor while cropping
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (IsDragging)
        {
            if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(); return; }
            DragTo(p);
            e.Handled = true;
        }
        else
        {
            Cursor = CursorFor(HitPart(p));
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsDragging) return;
        EndDrag();
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _dragging = Part.None;
    }

    // ---- the frame ---------------------------------------------------------------------------------------------------------

    internal void BeginDrag(Point p)
    {
        _dragging = HitPart(p);
        _startPoint = p;
        _startCrop = _crop;
    }

    // Moves / resizes the frame by how far the pointer has travelled since BeginDrag; the frame stays inside the picture.
    internal void DragTo(Point p)
    {
        if (_dragging == Part.None) return;
        var dx = p.X - _startPoint.X;
        var dy = p.Y - _startPoint.Y;
        var w = _image.RenderSize.Width; var h = _image.RenderSize.Height;
        double left = _startCrop.Left, top = _startCrop.Top, right = _startCrop.Right, bottom = _startCrop.Bottom;

        if (_dragging == Part.Move)
        {
            dx = Math.Clamp(dx, -left, w - right);
            dy = Math.Clamp(dy, -top, h - bottom);
            left += dx; right += dx; top += dy; bottom += dy;
        }
        else
        {
            if (_dragging is Part.Left or Part.TopLeft or Part.BottomLeft) left = Math.Clamp(left + dx, 0, right - MinSide);
            if (_dragging is Part.Right or Part.TopRight or Part.BottomRight) right = Math.Clamp(right + dx, left + MinSide, w);
            if (_dragging is Part.Top or Part.TopLeft or Part.TopRight) top = Math.Clamp(top + dy, 0, bottom - MinSide);
            if (_dragging is Part.Bottom or Part.BottomLeft or Part.BottomRight) bottom = Math.Clamp(bottom + dy, top + MinSide, h);
        }

        _crop = new Rect(left, top, right - left, bottom - top);
        InvalidateVisual();
    }

    internal void EndDrag() => _dragging = Part.None;
}
