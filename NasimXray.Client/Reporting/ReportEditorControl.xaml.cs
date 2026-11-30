using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NasimXray.Client.Services;
using NasimXray.Shared.Reports;

namespace NasimXray.Client.Reporting;

// The Word-like report editor: a ribbon of formatting tools above a white A4 sheet on which the body of the report is
// written. The letterhead and patient block at the top of the sheet are generated from the patient and exam records
// (read-only); everything below is the radiologist's own formatted text, tables included.
public partial class ReportEditorControl : UserControl
{
    private static readonly double[] FontSizesPt = { 8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48 };

    private ReportLayout _layout = new();
    private ReportPaperSettings _paper = ReportPaperSettings.Load();
    private ReportInfo? _info;
    private bool _suppress;
    private bool _userZoomed;
    private bool _settingZoom;
    private readonly DispatcherTimer _pageTimer;

    public ReportEditorControl()
    {
        InitializeComponent();

        _pageTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        _pageTimer.Tick += (_, _) => { _pageTimer.Stop(); UpdatePageCount(); };

        FontBox.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        SizeBox.ItemsSource = FontSizesPt.Select(s => s.ToString("0.#", CultureInfo.InvariantCulture)).ToList();
        FontBox.AddHandler(PreviewKeyDownEvent, new KeyEventHandler(FontBox_KeyDown));
        SizeBox.AddHandler(PreviewKeyDownEvent, new KeyEventHandler(SizeBox_KeyDown));

        NewTableRows.ItemsSource = Enumerable.Range(1, 30).ToList();
        NewTableCols.ItemsSource = Enumerable.Range(1, 10).ToList();
        NewTableRows.SelectedItem = 3;
        NewTableCols.SelectedItem = 3;

        FillMarginAndOrientation();
        FillPrintOn();
        FillTableCombos();

        DataObject.AddPastingHandler(EditorBox, OnPasting);
        EditorBox.LayoutUpdated += (_, _) => UpdateGuides();
        HeaderHost.SizeChanged += (_, _) => UpdateEditorMinHeight();
        PageScroller.SizeChanged += (_, _) => FitZoomIfNotChosen();
        Loaded += (_, _) => FitZoomIfNotChosen();
        PreviewKeyDown += Control_PreviewKeyDown;

        ApplyLayout(_layout, raise: false);
        EditorBox.Document = ReportDocumentIO.CreateBlank();
        UpdateToolbar();
    }

    public event EventHandler? ContentChanged;
    public event EventHandler? LayoutChanged;

    // Used by the template menu (the radiologist's own templates live on the server).
    public ApiClient? Api { get; set; }

    public RichTextBox Editor => EditorBox;

    // The report's own page settings (stored with the report) ...
    public ReportLayout Layout => _layout;

    // ... and what is really used on this PC: the same, or the pre-printed paper's margins when that mode is chosen.
    public ReportLayout EffectiveLayout => _layout.WithPaper(_paper);
    public ReportPaperSettings Paper => _paper;
    public event EventHandler? PaperChanged;
    public ReportInfo? Info => _info;
    public int PageCount { get; private set; } = 1;

    private string Res(string key) => (string)FindResource(key);

    // ---- document -------------------------------------------------------------------------------------------------

    public void SetDocument(FlowDocument document, ReportLayout layout)
    {
        _suppress = true;
        try
        {
            document.PagePadding = new Thickness(0);
            EditorBox.IsUndoEnabled = false; // a fresh document starts with an empty undo history
            EditorBox.Document = document;
            EditorBox.IsUndoEnabled = true;
            ApplyLayout(layout, raise: false);
        }
        finally
        {
            _suppress = false;
        }

        EditorBox.CaretPosition = EditorBox.Document.ContentStart;
        UpdateToolbar();
        SchedulePageCount();
    }

    // The text that is stored: scrubbed down to the whitelisted formatting so the server accepts it.
    public string GetDocumentXaml() => ReportDocumentGuard.Scrub(ReportDocumentIO.Serialize(EditorBox.Document));

    // The body and page settings as a template would store them: like GetDocumentXaml, but with this report's patient and
    // exam details put back as [[tokens]].
    public (string ContentXaml, string LayoutJson) GetTemplateContent()
    {
        var copy = CloneDocument();
        if (_info is not null) ReportTemplates.TokenizeForSave(copy, _info, RadiologistName);
        return (ReportDocumentGuard.Scrub(ReportDocumentIO.Serialize(copy)), _layout.ToJson());
    }

    // A private copy of the body, for printing and the preview, that the radiologist's edits cannot disturb.
    public FlowDocument CloneDocument() => ReportDocumentIO.TryLoad(GetDocumentXaml(), out _) ?? ReportDocumentIO.CreateBlank();

    public string GetPlainText() => ReportDocumentIO.ToPlainText(EditorBox.Document);

    public bool IsEmpty => ReportDocumentIO.IsEmpty(EditorBox.Document);

    public bool IsReadOnly
    {
        get => EditorBox.IsReadOnly;
        set
        {
            EditorBox.IsReadOnly = value;
            UpdatePictureTools();   // handles and the picture buttons follow the read-only state
            Ribbon.IsEnabled = !value;
            Ribbon.Opacity = value ? 0.55 : 1;
            if (value) { FindBar.Visibility = Visibility.Collapsed; }
        }
    }

    public void SetInfo(ReportInfo info)
    {
        _info = info;
        RebuildHeader();
    }

    // The measurements shown in the header follow what is typed in the side panel.
    public void RefreshHeader() => RebuildHeader();

    private void RebuildHeader()
    {
        var effective = EffectiveLayout;
        HeaderHost.Content = _info is null ? null : ReportHeader.BuildFirstPage(_info, effective.ContentWidth, effective.PrePrinted);
    }

    public void Focus_() => EditorBox.Focus();

    // ---- page layout, zoom, page count ----------------------------------------------------------------------------

    private void FillMarginAndOrientation()
    {
        _suppress = true;
        MarginBox.Items.Clear();
        foreach (var (key, mm) in new[] { ("Rte.MarginNormal", 20.0), ("Rte.MarginNarrow", 15.0), ("Rte.MarginWide", 25.0), ("Rte.MarginExtraWide", 30.0) })
            MarginBox.Items.Add(new ComboBoxItem { Content = string.Format(CultureInfo.InvariantCulture, Res(key), mm), Tag = mm });

        OrientationBox.Items.Clear();
        OrientationBox.Items.Add(new ComboBoxItem { Content = Res("Rte.Portrait"), Tag = false });
        OrientationBox.Items.Add(new ComboBoxItem { Content = Res("Rte.Landscape"), Tag = true });
        _suppress = false;
        SyncLayoutCombos();
    }

    private void SyncLayoutCombos()
    {
        _suppress = true;
        var margin = MarginBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag is double mm && Math.Abs(mm - _layout.MarginMm) < 0.01);
        MarginBox.SelectedItem = margin;
        if (margin is null) MarginBox.Text = string.Format(CultureInfo.InvariantCulture, "{0:0.#} mm", _layout.MarginMm);
        OrientationBox.SelectedIndex = _layout.Landscape ? 1 : 0;
        // Pre-printed paper fixes both: its own margins, portrait.
        var fixedByPaper = _paper.PrePrinted;
        MarginBox.IsEnabled = !fixedByPaper;
        OrientationBox.IsEnabled = !fixedByPaper;
        _suppress = false;
    }

    public void ApplyLayout(ReportLayout layout, bool raise = true)
    {
        _layout = layout.Clone().Normalized();
        ApplyGeometry();
        if (raise) LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    // Sizes the sheet, margins, letterhead picture and header block for the report's layout on this PC's paper.
    private void ApplyGeometry()
    {
        var effective = EffectiveLayout;
        Sheet.Width = effective.PageWidth;
        Sheet.MinHeight = effective.PageHeight;
        SheetContent.Margin = new Thickness(effective.MarginLeft, effective.MarginTop, effective.MarginRight, effective.MarginBottom);
        Guides.Configure(effective.MarginTop, effective.ContentHeight);
        // A picture wider than the new text column would be cut off at the edge of the page.
        ReportPictures.ClampWidths(EditorBox.Document, effective.ContentWidth);

        // On pre-printed paper the letterhead picture sits behind the text, so the radiologist sees where the words land.
        Sheet.Background = effective.PrePrinted && _paper.LoadLetterhead() is { } picture
            ? new ImageBrush(picture) { Stretch = Stretch.Fill }
            : Brushes.White;

        RebuildHeader();
        UpdateEditorMinHeight();
        SyncLayoutCombos();
        SyncPrintOn();
        FitZoomIfNotChosen();
        SchedulePageCount();
    }

    // ---- print on: our own page, or the clinic's pre-printed paper -------------------------------------------------

    private void FillPrintOn()
    {
        _suppress = true;
        PrintOnBox.Items.Clear();
        PrintOnBox.Items.Add(new ComboBoxItem { Content = Res("Rte.PrintOnSystem"), Tag = false });
        PrintOnBox.Items.Add(new ComboBoxItem { Content = Res("Rte.PrintOnPrePrinted"), Tag = true });
        _suppress = false;
        SyncPrintOn();
    }

    private void SyncPrintOn()
    {
        _suppress = true;
        PrintOnBox.SelectedIndex = _paper.PrePrinted ? 1 : 0;
        PaperSetupButton.Visibility = _paper.PrePrinted ? Visibility.Visible : Visibility.Collapsed;
        _suppress = false;
    }

    private void PrintOn_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || PrintOnBox.SelectedItem is not ComboBoxItem { Tag: bool prePrinted }) return;
        var paper = _paper.Clone();
        paper.PrePrinted = prePrinted;
        ApplyPaper(paper);
    }

    private void PaperSetup_Click(object sender, RoutedEventArgs e)
    {
        var result = PaperSetupDialog.Show(Window.GetWindow(this), _paper, TestPrintPaper);
        if (result is not null) ApplyPaper(result);
    }

    // Stores this PC's paper settings and re-lays the sheet out for them.
    private void ApplyPaper(ReportPaperSettings paper)
    {
        _paper = paper.Normalize();
        try { _paper.Save(); }
        catch (Exception ex) { Serilog.Log.Warning(ex, "Could not save the report paper settings"); }
        ApplyGeometry();
        PaperChanged?.Invoke(this, EventArgs.Empty);
    }

    // The preview can change the mode too: pick up whatever is stored now.
    public void ReloadPaperSettings()
    {
        _paper = ReportPaperSettings.Load();
        ApplyGeometry();
    }

    // One test page with the report's text area filled with numbered lines, to hold against the real letterhead paper.
    private void TestPrintPaper(ReportPaperSettings paper)
    {
        var sample = ReportPaperTest.Build(paper, out var info, out var layout);
        ReportPrinting.Print(Window.GetWindow(this), new ReportPaginator(sample, info, layout, blackAndWhite: true), layout, true, "Letterhead alignment test");
    }

    private void Margin_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || MarginBox.SelectedItem is not ComboBoxItem { Tag: double mm }) return;
        var layout = _layout.Clone();
        layout.MarginMm = mm;
        ApplyLayout(layout);
    }

    private void Orientation_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress || OrientationBox.SelectedItem is not ComboBoxItem { Tag: bool landscape }) return;
        var layout = _layout.Clone();
        layout.Landscape = landscape;
        ApplyLayout(layout);
    }

    // The writing area always reaches the bottom of the first page, so a click anywhere on the white sheet lands in the text.
    private void UpdateEditorMinHeight() =>
        EditorBox.MinHeight = Math.Max(120, EffectiveLayout.ContentHeight - HeaderHost.ActualHeight);

    private void UpdateGuides() =>
        Guides.SetUsedBottom(EffectiveLayout.MarginTop + HeaderHost.ActualHeight + EditorBox.ExtentHeight);

    private void Zoom_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // The slider reports its first value while the page is still being built from XAML.
        if (ZoomTransform is null || ZoomText is null) return;
        var scale = Math.Clamp(e.NewValue, 50, 200) / 100.0;
        ZoomTransform.ScaleX = scale;
        ZoomTransform.ScaleY = scale;
        ZoomText.Text = $"{Math.Round(scale * 100)}%";
        if (!_settingZoom) _userZoomed = true;
    }

    // On a narrow window the page is scaled down to fit instead of hiding its right edge (until the user picks a zoom).
    private void FitZoomIfNotChosen()
    {
        if (_userZoomed || PageScroller.ActualWidth < 100) return;
        var available = PageScroller.ActualWidth - 48 - SystemParameters.VerticalScrollBarWidth - 8;
        var fit = Math.Clamp(Math.Floor(available / EffectiveLayout.PageWidth * 100), 50, 100);
        _settingZoom = true;
        ZoomSlider.Value = fit;
        _settingZoom = false;
    }

    private void SchedulePageCount()
    {
        _pageTimer.Stop();
        _pageTimer.Start();
    }

    private void UpdatePageCount()
    {
        PageCount = ReportPrinting.CountPages(this);
        PageInfoText.Text = string.Format(CultureInfo.InvariantCulture, Res("Rte.PageInfo"), PageCount);
    }

    // ---- editor events --------------------------------------------------------------------------------------------

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppress) return;
        ContentChanged?.Invoke(this, EventArgs.Empty);
        SchedulePageCount();
        UpdateToolbar();
        TrackPictureUndo(e.UndoAction);
    }

    private void Editor_SelectionChanged(object sender, RoutedEventArgs e) => UpdateToolbar();

    // The text area has no scroll bar of its own (the sheet grows), so the wheel scrolls the page; Ctrl+wheel zooms.
    private void Editor_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            _userZoomed = true;
            ZoomSlider.Value = Math.Clamp(ZoomSlider.Value + (e.Delta > 0 ? 10 : -10), ZoomSlider.Minimum, ZoomSlider.Maximum);
        }
        else
        {
            PageScroller.ScrollToVerticalOffset(PageScroller.VerticalOffset - e.Delta);
        }
        e.Handled = true;
    }

    private void Ribbon_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // The Table tab can disappear while selected (the cursor left the table): fall back to Home.
        if (e.OriginalSource != Ribbon) e.Handled = true;
    }

    private void Control_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (ctrl && (e.Key == Key.F || e.Key == Key.H) && !EditorBox.IsReadOnly)
        {
            OpenFind(replace: e.Key == Key.H);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.F && EditorBox.IsReadOnly)
        {
            OpenFind(replace: false);
            e.Handled = true;
        }
        else if (e.Key == Key.F3)
        {
            FindNext(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && FindBar.Visibility == Visibility.Visible)
        {
            CloseFind();
            e.Handled = true;
        }
    }

    // Keyboard shortcuts that must act on the physical side / the combined underline-strike state.
    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (IsCropping)
        {
            // While the crop frame is up: Enter cuts, Esc leaves; other keys must not replace the selected picture.
            if (e.Key == Key.Enter) ApplyCrop();
            else if (e.Key == Key.Escape) CancelCrop();
            if (e.Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)) e.Handled = true;
            return;
        }
        if (EditorBox.IsReadOnly) return;
        if (HandlePictureArrow(e)) return;   // a selected picture is moved by the arrow keys
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        if (ctrl && !shift)
        {
            switch (e.Key)
            {
                case Key.U: UnderlineButton.IsChecked = !(UnderlineButton.IsChecked == true); Underline_Click(this, e); e.Handled = true; return;
                case Key.L: SetAlignment(HorizontalAlignment.Left); e.Handled = true; return;
                case Key.E: SetAlignment(HorizontalAlignment.Center); e.Handled = true; return;
                case Key.R: SetAlignment(HorizontalAlignment.Right); e.Handled = true; return;
                case Key.J: SetAlignment(HorizontalAlignment.Stretch); e.Handled = true; return;
            }
        }

        if (e.Key == Key.Tab && !ctrl && TableOps.FindCell(EditorBox.Selection.Start) is { } cell)
        {
            MoveToNextCell(cell, backwards: shift);
            e.Handled = true;
        }
    }

    // A paste is one of: a picture (screenshot, copied image, picture files) -> inserted as a report picture; text (with
    // its formatting) -> pasted, and any object that came along with it other than a report picture is dropped; anything
    // else -> refused.
    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        var data = e.DataObject;

        if (!HasRealText(data))
        {
            var pictures = PicturesFromClipboard(data, out var errorKey);
            if (pictures is not null)
            {
                e.CancelCommand();
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
                {
                    if (errorKey is not null) ShowPictureProblem(errorKey);
                    if (pictures.Count > 0) InsertPictures(pictures, at: null);
                }));
                return;
            }
        }

        var hasText = data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Text)
                      || data.GetDataPresent(DataFormats.Rtf) || data.GetDataPresent(DataFormats.Xaml) || data.GetDataPresent(DataFormats.Html);
        if (!hasText)
        {
            e.CancelCommand();
            return;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            // A report picture copied inside the editor arrives with its bytes but not its pixels: put them back.
            ReportPictures.Rehydrate(EditorBox.Document);
            RemoveEmbeddedObjects();
        }));
    }

    private void RemoveEmbeddedObjects()
    {
        var doc = EditorBox.Document;
        var doomed = new List<TextElement>();
        for (var p = doc.ContentStart; p != null && p.CompareTo(doc.ContentEnd) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            if (p.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.ElementStart) continue;
            var element = p.GetAdjacentElement(LogicalDirection.Forward);
            // Report pictures stay; any other embedded object (from Word, a web page ...) goes.
            if (element is InlineUIContainer { Child: Image picture } && ReportPictures.IsReportPicture(picture)) continue;
            if (element is InlineUIContainer or BlockUIContainer or Figure or Floater)
                doomed.Add((TextElement)element);
        }

        foreach (var element in doomed)
        {
            switch (element.Parent)
            {
                case Paragraph para when element is Inline inline: para.Inlines.Remove(inline); break;
                case Span span when element is Inline inline: span.Inlines.Remove(inline); break;
                case FlowDocument fd when element is Block block: fd.Blocks.Remove(block); break;
                case TableCell cell when element is Block block: cell.Blocks.Remove(block); break;
                case ListItem item when element is Block block: item.Blocks.Remove(block); break;
                case Section section when element is Block block: section.Blocks.Remove(block); break;
            }
        }

        if (doomed.Count > 0)
            PageInfoText.Text = Res("Rte.PicturesRemoved");
    }

    // ---- toolbar state --------------------------------------------------------------------------------------------

    private void UpdateToolbar()
    {
        if (_suppress) return;
        _suppress = true;
        try
        {
            var sel = EditorBox.Selection;

            BoldButton.IsChecked = sel.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w >= FontWeights.SemiBold;
            ItalicButton.IsChecked = sel.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle s && s == FontStyles.Italic;
            var decorations = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            UnderlineButton.IsChecked = HasDecoration(decorations, TextDecorationLocation.Underline);
            StrikeButton.IsChecked = HasDecoration(decorations, TextDecorationLocation.Strikethrough);

            if (sel.GetPropertyValue(TextElement.FontFamilyProperty) is FontFamily family)
                FontBox.Text = family.Source;
            else
                FontBox.Text = string.Empty;

            SizeBox.Text = sel.GetPropertyValue(TextElement.FontSizeProperty) is double size
                ? (size * 0.75).ToString("0.#", CultureInfo.InvariantCulture)
                : string.Empty;

            var paragraph = sel.Start.Paragraph;
            var alignment = paragraph is null ? (HorizontalAlignment?)null : ToPhysical(paragraph);
            AlignLeftButton.IsChecked = alignment == HorizontalAlignment.Left;
            AlignCenterButton.IsChecked = alignment == HorizontalAlignment.Center;
            AlignRightButton.IsChecked = alignment == HorizontalAlignment.Right;
            AlignJustifyButton.IsChecked = alignment == HorizontalAlignment.Stretch;
            LtrButton.IsChecked = paragraph is not null && paragraph.FlowDirection == FlowDirection.LeftToRight;
            RtlButton.IsChecked = paragraph is not null && paragraph.FlowDirection == FlowDirection.RightToLeft;

            var list = paragraph?.Parent is ListItem item ? item.Parent as List : null;
            BulletsButton.IsChecked = list is not null && list.MarkerStyle is TextMarkerStyle.Disc or TextMarkerStyle.Circle or TextMarkerStyle.Square or TextMarkerStyle.Box;
            NumbersButton.IsChecked = list is not null && list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman;

            UndoButton.IsEnabled = EditorBox.CanUndo;
            RedoButton.IsEnabled = EditorBox.CanRedo;

            UpdateTableTab();
            UpdatePictureTools();
        }
        finally
        {
            _suppress = false;
        }
    }

    private static bool HasDecoration(TextDecorationCollection? decorations, TextDecorationLocation location) =>
        decorations is not null && decorations.Any(d => d.Location == location);

    private static List<Paragraph> GetParagraphs(TextSelection selection)
    {
        var result = new List<Paragraph>();
        var start = selection.Start;
        var end = selection.End;
        for (var p = start; p != null && p.CompareTo(end) <= 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
            if (p.Paragraph is { } paragraph && !result.Contains(paragraph))
                result.Add(paragraph);
        if (result.Count == 0 && start.Paragraph is { } single) result.Add(single);
        return result;
    }
}
