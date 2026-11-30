using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NasimXray.Client.Services;

// Printing a one-page document (an invoice, a referring physician's details) on a normal printer: the Windows print window opens
// with A5 or A6 portrait already chosen and the page is laid out for that sheet - no frame or border, just the content centred
// near the top, as wide as the sheet allows (shrunk further if it would otherwise run off the bottom). Also builds the small
// "which printer?" menu the Print buttons show: A5, A6 or the thermal receipt printer.
public static class PaperPrinter
{
    private const double A5Width = 500;   // about 13 cm: fits an A5 sheet with margins
    private const double A6Width = 340;   // about 9 cm: fits an A6 sheet with margins

    // build() returns the content laid out at designWidth; it is called once per print. Returns false when cancelled or failed.
    public static bool Print(Window? owner, string jobTitle, Func<FrameworkElement> build, double designWidth, PageMediaSizeName paper)
    {
        var small = paper == PageMediaSizeName.ISOA6;
        var maxWidth = small ? A6Width : A5Width;
        var sideMargin = small ? 20.0 : 30.0;
        var topMargin = small ? 24.0 : 40.0;
        var bottomMargin = small ? 16.0 : 24.0;
        try
        {
            var dialog = new PrintDialog();
            try
            {
                dialog.PrintTicket.PageMediaSize = new PageMediaSize(paper);
                dialog.PrintTicket.PageOrientation = PageOrientation.Portrait;
            }
            catch (Exception ex)
            {
                // A printer without that paper simply starts on its own default; the user can still change it in the window.
                Serilog.Log.Debug(ex, "Could not preset {Paper} for the printout", paper);
            }
            if (dialog.ShowDialog() != true) return false;

            var area = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
            var content = build();
            content.Measure(new Size(designWidth, double.PositiveInfinity));
            var contentHeight = Math.Max(1, content.DesiredSize.Height);

            var widthScale = Math.Min(Math.Max(200, area.Width - 2 * sideMargin), maxWidth) / designWidth;
            var heightScale = Math.Max(0.4, (area.Height - topMargin - bottomMargin) / contentHeight);
            var scale = Math.Min(widthScale, heightScale);

            content.LayoutTransform = new ScaleTransform(scale, scale);
            content.HorizontalAlignment = HorizontalAlignment.Center;
            content.VerticalAlignment = VerticalAlignment.Top;
            content.Margin = new Thickness(0, topMargin, 0, 0);

            var page = new Grid { Width = area.Width, Height = area.Height, Background = Brushes.White };
            page.Children.Add(content);
            page.Measure(area);
            page.Arrange(new Rect(area));
            page.UpdateLayout();

            dialog.PrintVisual(page, jobTitle);
            return true;
        }
        catch (Exception ex) when (ex is PrintQueueException or PrintSystemException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Serilog.Log.Warning(ex, "Printing {Job} failed", jobTitle);
            var text = Res("RefPhysicians.PrintFailed");
            var title = Res("App.Title");
            if (owner is not null) MessageBox.Show(owner, text, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            else MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    // The small menu under a Print button: normal printer A5, normal printer A6, thermal receipt printer.
    public static void ShowMenu(FrameworkElement anchor, Window? owner, string jobTitle, Func<FrameworkElement> build, double designWidth, Action thermal)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };

        var a5 = new MenuItem { Header = Res("RefPhysicians.PrintNormal"), ToolTip = Res("RefPhysicians.PrintNormalTip") };
        a5.Click += (_, _) => Print(owner, jobTitle, build, designWidth, PageMediaSizeName.ISOA5);
        menu.Items.Add(a5);

        var a6 = new MenuItem { Header = Res("RefPhysicians.PrintSmall"), ToolTip = Res("RefPhysicians.PrintSmallTip") };
        a6.Click += (_, _) => Print(owner, jobTitle, build, designWidth, PageMediaSizeName.ISOA6);
        menu.Items.Add(a6);

        var roll = new MenuItem { Header = Res("RefPhysicians.PrintThermal"), ToolTip = Res("RefPhysicians.PrintThermalTip") };
        roll.Click += (_, _) => thermal();
        menu.Items.Add(roll);

        menu.IsOpen = true;
    }

    private static string Res(string key) => (string)Application.Current.FindResource(key);
}
