using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using NasimXray.Client.Helpers;
using NasimXray.Shared.Dtos.ExamOrders;
using NasimXray.Shared.Dtos.Patients;
using System.Windows.Documents;

namespace NasimXray.Client.Reporting;

// Setup of the clinic's pre-printed letterhead paper on this PC: how much room its header and footer artwork take, and
// the letterhead picture to show behind the report on screen. A test page can be printed to check the fit on the real paper.
public static class PaperSetupDialog
{
    private static string Res(string key) => (string)Application.Current.FindResource(key);
    private static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
    private static Style Style(string key) => (Style)Application.Current.FindResource(key);

    public static ReportPaperSettings? Show(Window? owner, ReportPaperSettings current, Action<ReportPaperSettings> testPrint)
    {
        var working = current.Clone();
        ReportPaperSettings? result = null;

        var window = new Window
        {
            Title = Res("Rte.PaperSetupTitle"),
            Owner = owner,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            FlowDirection = AppSessionProxy.Instance.FlowDirection,
            Background = Brush("PrimaryBrush"),
        };

        TextBox Field(double value) => new()
        {
            Style = Style("ModernTextBox"), FlowDirection = FlowDirection.LeftToRight,
            Text = value.ToString("0.#", CultureInfo.InvariantCulture),
        };
        TextBlock Label(string key) => new()
        {
            Text = Res(key), FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4), Foreground = Brush("TextSecondaryBrush"),
        };

        var top = Field(working.TopMm);
        var bottom = Field(working.BottomMm);
        var left = Field(working.LeftMm);
        var right = Field(working.RightMm);

        var marginsGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        marginsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        marginsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        marginsGrid.ColumnDefinitions.Add(new ColumnDefinition());
        marginsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        marginsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
        marginsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        void Place(string labelKey, TextBox box, int row, int column)
        {
            var stack = new StackPanel { Children = { Label(labelKey), box } };
            Grid.SetRow(stack, row);
            Grid.SetColumn(stack, column);
            marginsGrid.Children.Add(stack);
        }
        Place("Rte.MarginTopMm", top, 0, 0);
        Place("Rte.MarginBottomMm", bottom, 0, 2);
        Place("Rte.MarginLeftMm", left, 2, 0);
        Place("Rte.MarginRightMm", right, 2, 2);

        var thumbnail = new Image { Height = 110, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 12, 0) };
        var imageName = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextMutedBrush") };
        var error = new TextBlock { FontSize = 12, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Foreground = Brush("DangerBrush") };

        void ShowImage()
        {
            var picture = working.LoadLetterhead();
            thumbnail.Source = picture;
            imageName.Text = picture is null ? Res("Rte.NoLetterheadImage") : Res("Rte.LetterheadImageSet");
        }

        var choose = new Button { Content = Res("Rte.ChooseImage"), Style = Style("SecondaryButton"), Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 0) };
        choose.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Title = Res("Rte.ChooseImage"), Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.webp|All files|*.*" };
            if (dialog.ShowDialog(window) != true) return;
            var stored = ReportPaperSettings.ImportLetterhead(dialog.FileName);
            if (stored is null)
            {
                error.Text = Res("Rte.LetterheadUnreadable");
                error.Visibility = Visibility.Visible;
                return;
            }
            error.Visibility = Visibility.Collapsed;
            working.LetterheadImagePath = stored;
            ShowImage();
        };
        var clear = new Button { Content = Res("Rte.ClearImage"), Style = Style("SecondaryButton"), Padding = new Thickness(14, 0, 14, 0) };
        clear.Click += (_, _) => { working.LetterheadImagePath = null; ShowImage(); };

        var hint = new TextBlock
        {
            Text = Res("Rte.LetterheadHint"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextMutedBrush"), Margin = new Thickness(0, 10, 0, 0),
        };

        // Reads the four margins; null (and a message) when one is not a number.
        ReportPaperSettings? Read()
        {
            double? Parse(TextBox box) =>
                double.TryParse(box.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

            if (Parse(top) is not { } t || Parse(bottom) is not { } b || Parse(left) is not { } l || Parse(right) is not { } r)
            {
                error.Text = Res("Rte.MarginsInvalid");
                error.Visibility = Visibility.Visible;
                return null;
            }

            error.Visibility = Visibility.Collapsed;
            var settings = working.Clone();
            settings.PrePrinted = current.PrePrinted;
            settings.TopMm = t; settings.BottomMm = b; settings.LeftMm = l; settings.RightMm = r;
            return settings.Normalize();
        }

        var test = new Button { Content = Res("Rte.TestPrint"), Style = Style("SecondaryButton"), Padding = new Thickness(16, 0, 16, 0) };
        test.Click += (_, _) =>
        {
            if (Read() is not { } settings) return;
            settings.PrePrinted = true;
            try { testPrint(settings); }
            catch (Exception ex) { MessageBox.Show(window, ex.Message, Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        };
        var cancel = new Button { Content = Res("Rte.Cancel"), Style = Style("SecondaryButton"), Padding = new Thickness(20, 0, 20, 0), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        var save = new Button { Content = Res("Rte.Save"), Style = Style("PrimaryButton"), Padding = new Thickness(24, 0, 24, 0), IsDefault = true };
        save.Click += (_, _) =>
        {
            if (Read() is not { } settings) return;
            result = settings;
            window.DialogResult = true;
        };

        var buttons = new DockPanel { Margin = new Thickness(0, 18, 0, 0), LastChildFill = false };
        DockPanel.SetDock(test, Dock.Left);
        var rightButtons = new StackPanel { Orientation = Orientation.Horizontal, Children = { cancel, save } };
        DockPanel.SetDock(rightButtons, Dock.Right);
        buttons.Children.Add(test);
        buttons.Children.Add(rightButtons);

        window.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                new TextBlock { Text = Res("Rte.PaperSetupIntro"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brush("TextMutedBrush"), Margin = new Thickness(0, 0, 0, 14) },
                marginsGrid,
                Label("Rte.LetterheadImage"),
                new StackPanel { Orientation = Orientation.Horizontal, Children = { thumbnail, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children =
                    { imageName, new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { choose, clear } } } } } },
                hint, error, buttons,
            },
        };
        ShowImage();
        window.ShowDialog();
        return result;
    }
}

// The page printed by "Test print" in the paper setup: the body area filled with numbered lines, so holding it against
// the real letterhead shows at a glance whether the text starts and ends inside the paper's clear area.
public static class ReportPaperTest
{
    public static FlowDocument Build(ReportPaperSettings paper, out ReportInfo info, out ReportLayout layout)
    {
        var dari = Helpers.AppSession.Language == Helpers.AppLanguage.Dari;
        info = new ReportInfo
        {
            Patient = new PatientDto { Id = 0, PatientCode = "TEST", FullName = dari ? "مریض آزمایشی" : "Test Patient", Sex = "Male", DateOfBirth = DateTime.Today.AddYears(-40) },
            Order = new ExamOrderDto { Id = 0, ExamNumber = "TEST", ExamTypeName = dari ? "چاپ آزمایشی" : "Alignment test", CreatedAt = DateTime.Now },
            IsFinalized = true,
        };

        var settings = paper.Clone();
        settings.PrePrinted = true;
        layout = new ReportLayout().WithPaper(settings);

        var doc = ReportDocumentIO.NewDocument();
        var intro = ReportDocumentIO.NewParagraph(
            dari ? $"فاصله بالا {settings.TopMm:0.#} mm، پایین {settings.BottomMm:0.#} mm، چپ {settings.LeftMm:0.#} mm، راست {settings.RightMm:0.#} mm. همه سطرها باید در بخش خالی کاغذ باشند."
                 : $"Margins: top {settings.TopMm:0.#} mm, bottom {settings.BottomMm:0.#} mm, left {settings.LeftMm:0.#} mm, right {settings.RightMm:0.#} mm. Every line should sit inside the clear area of the paper.",
            bold: true);
        if (dari) intro.FlowDirection = FlowDirection.RightToLeft;
        doc.Blocks.Add(intro);
        for (var i = 1; i <= 45; i++)
        {
            var line = ReportDocumentIO.NewParagraph(dari ? $"سطر {i} — این نوشته باید از سرصفحه و پاصفحه کاغذ پاک و جدا بماند." : $"Line {i} — this text must stay clear of the paper's header and footer artwork.");
            if (dari) line.FlowDirection = FlowDirection.RightToLeft;
            doc.Blocks.Add(line);
        }
        return doc;
    }
}
