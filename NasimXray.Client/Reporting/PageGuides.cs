using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NasimXray.Client.Reporting;

// Dashed "page break" lines drawn over the continuous sheet where the printed pages will end, so a radiologist can
// see roughly how long the report is. They are placed from the page size; the print preview shows the exact pages.
public sealed class PageGuides : FrameworkElement
{
    private double _margin;
    private double _flowHeight;
    private readonly Pen _pen = new(new SolidColorBrush(Color.FromRgb(0x9C, 0xA3, 0xAF)), 1) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) };

    private double _usedBottom;

    public void Configure(double margin, double flowHeight)
    {
        _margin = margin;
        _flowHeight = flowHeight;
        InvalidateVisual();
    }

    // Where the report's text really ends (measured from the sheet's top edge): breaks are only drawn above it.
    public void SetUsedBottom(double usedBottom)
    {
        if (Math.Abs(usedBottom - _usedBottom) < 0.5) return;
        _usedBottom = usedBottom;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_flowHeight <= 0 || ActualWidth <= 0) return;

        var typeface = new Typeface("Segoe UI");
        for (var page = 1; ; page++)
        {
            var y = _margin + page * _flowHeight;
            // A break only exists if there is text beyond it.
            if (y >= _usedBottom - 2 || y >= ActualHeight) break;

            dc.DrawLine(_pen, new Point(0, y), new Point(ActualWidth, y));
            var label = new FormattedText($"{page + 1}", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, 10,
                _pen.Brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(label, new Point(ActualWidth - label.Width - 6, y + 2));
        }
    }
}
