using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using NasimXray.Client.Helpers;
using NasimXray.Client.Services;
using NasimXray.Client.Services.Receipt;

namespace NasimXray.Client.Views;

// Per-PC setup of the thermal receipt printer: which printer, 58/80 mm paper, fonts, margins, copies, cutting and the
// thank-you line, with a live preview built by the same code that prints the receipt.
public partial class ReceiptSettingsView : UserControl
{
    private static readonly int[] PaperWidths = { 58, 80 };
    private static readonly double[] Margins = { 0, 1, 2, 3, 4, 5 };
    private static readonly int[] CopyCounts = { 1, 2, 3, 4, 5 };
    private static readonly double[] FontSizes = { 7, 8, 9, 10, 11, 12 };

    private readonly ReceiptPrintSettings _saved;
    private bool _loading = true;

    public ReceiptSettingsView()
    {
        InitializeComponent();
        _saved = ClientSettings.Load().Receipt;
        Loaded += (_, _) => Initialize();
        AppSession.LanguageChanged += OnLanguageChanged;
        Unloaded += (_, _) => AppSession.LanguageChanged -= OnLanguageChanged;
    }

    private string Res(string key) => (string)FindResource(key);

    private void Initialize()
    {
        _loading = true;

        FillCombo(PaperBox, PaperWidths.Select(w => ($"{w} mm", (object)w)), _saved.PaperWidthMm);
        FillCombo(MarginBox, Margins.Select(m => ($"{m:0.#} mm", (object)m)), _saved.MarginMm);
        FillCombo(CopiesBox, CopyCounts.Select(n => (n.ToString(CultureInfo.InvariantCulture), (object)n)), _saved.Copies);
        FillCombo(FontBox, FontSizes.Select(f => ($"{f:0.#} pt", (object)f)), _saved.FontSize);
        FillCombo(SpacingBox, new[]
        {
            (Res("ReceiptSettings.SpacingTight"), (object)1.0),
            (Res("ReceiptSettings.SpacingNormal"), (object)1.15),
            (Res("ReceiptSettings.SpacingRelaxed"), (object)1.3),
            (Res("ReceiptSettings.SpacingWide"), (object)1.5),
        }, _saved.LineSpacing);

        var alignments = new[]
        {
            (Res("ReceiptSettings.Left"), (object)"Left"),
            (Res("ReceiptSettings.Center"), (object)"Center"),
            (Res("ReceiptSettings.Right"), (object)"Right"),
        };
        FillCombo(HeaderAlignBox, alignments, _saved.HeaderAlignment);
        FillCombo(FooterAlignBox, alignments, _saved.FooterAlignment);

        AutoCutCheck.IsChecked = _saved.AutoCut;
        LogoCheck.IsChecked = _saved.ShowLogo;
        FooterBox.Text = _saved.FooterMessage ?? string.Empty;

        LoadPrinters(_saved.PrinterName);

        _loading = false;
        RefreshPreview();
    }

    private void OnLanguageChanged()
    {
        // The combo labels and the receipt text are language-dependent: rebuild both from what is on screen now.
        var current = ReadForm();
        _saved.PrinterName = current.PrinterName;
        _saved.PaperWidthMm = current.PaperWidthMm;
        _saved.MarginMm = current.MarginMm;
        _saved.Copies = current.Copies;
        _saved.FontSize = current.FontSize;
        _saved.LineSpacing = current.LineSpacing;
        _saved.HeaderAlignment = current.HeaderAlignment;
        _saved.FooterAlignment = current.FooterAlignment;
        _saved.AutoCut = current.AutoCut;
        _saved.ShowLogo = current.ShowLogo;
        _saved.FooterMessage = current.FooterMessage;
        Dispatcher.BeginInvoke(new Action(Initialize));
    }

    private static void FillCombo(ComboBox box, IEnumerable<(string Label, object Value)> items, object selected)
    {
        box.Items.Clear();
        foreach (var (label, value) in items)
        {
            var item = new ComboBoxItem { Content = label, Tag = value };
            box.Items.Add(item);
            if (Equals(value, selected) || (value is double d && selected is double s && Math.Abs(d - s) < 0.001))
                box.SelectedItem = item;
        }
        if (box.SelectedItem is null && box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private static T? Selected<T>(ComboBox box, T? fallback = default) =>
        box.SelectedItem is ComboBoxItem { Tag: T value } ? value : fallback;

    private void LoadPrinters(string? preferred)
    {
        var names = ReceiptPrinter.GetPrinterNames().ToList();
        var missing = !string.IsNullOrWhiteSpace(preferred) && !names.Contains(preferred!, StringComparer.OrdinalIgnoreCase);
        if (missing) names.Insert(0, preferred!);

        PrinterBox.Items.Clear();
        foreach (var name in names) PrinterBox.Items.Add(name);
        PrinterBox.SelectedItem = !string.IsNullOrWhiteSpace(preferred) ? names.FirstOrDefault(n => string.Equals(n, preferred, StringComparison.OrdinalIgnoreCase)) : null;

        PrinterHint.Text = names.Count == 0 ? Res("ReceiptSettings.NoPrintersFound")
            : missing ? Res("ReceiptSettings.PrinterNotInstalled")
            : string.Empty;
        PrinterHint.Visibility = PrinterHint.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private ReceiptPrintSettings ReadForm()
    {
        var settings = new ReceiptPrintSettings
        {
            PrinterName = PrinterBox.SelectedItem as string,
            PaperWidthMm = Selected(PaperBox, 80),
            MarginMm = Selected(MarginBox, 2.0),
            Copies = Selected(CopiesBox, 1),
            FontSize = Selected(FontBox, 9.0),
            LineSpacing = Selected(SpacingBox, 1.15),
            HeaderAlignment = Selected(HeaderAlignBox, "Center")!,
            FooterAlignment = Selected(FooterAlignBox, "Center")!,
            AutoCut = AutoCutCheck.IsChecked == true,
            ShowLogo = LogoCheck.IsChecked == true,
            FooterMessage = string.IsNullOrWhiteSpace(FooterBox.Text) ? null : FooterBox.Text.Trim(),
        };
        settings.Normalize();
        return settings;
    }

    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        HideStatus();
        RefreshPreview();
    }

    private void RefreshPrinters_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;
        LoadPrinters(PrinterBox.SelectedItem as string);
        _loading = false;
    }

    private void RefreshPreview()
    {
        var settings = ReadForm();
        var isDari = AppSession.Language == AppLanguage.Dari;
        var paperWidth = ReceiptBuilder.MmToDip(settings.PaperWidthMm);
        var margin = ReceiptBuilder.MmToDip(settings.MarginMm);
        var contentWidth = paperWidth - 2 * margin;

        var panel = new StackPanel { Width = contentWidth, Margin = new Thickness(margin, margin, margin, margin) };
        foreach (var block in ReceiptBuilder.Build(ReceiptBuilder.SampleInvoice(isDari), settings, contentWidth, isDari))
            panel.Children.Add(block);

        PaperHost.Width = paperWidth + 2; // + the sheet's 1 px border on each side, so the content keeps its true width
        PaperHost.Child = panel;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var settings = ReadForm();
        try
        {
            var client = ClientSettings.Load();
            client.Receipt = settings;
            client.Save();
            ShowStatus(Res("ReceiptSettings.Saved"), error: false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, error: true);
        }
    }

    private void TestPrint_Click(object sender, RoutedEventArgs e)
    {
        HideStatus();
        ReceiptPrintService.PrintTest(Window.GetWindow(this), ReadForm());
    }

    private void ShowStatus(string message, bool error)
    {
        StatusText.Text = message;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, error ? "DangerBrush" : "SuccessBrush");
        StatusText.Visibility = Visibility.Visible;
    }

    private void HideStatus() => StatusText.Visibility = Visibility.Collapsed;
}
