using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using NasimXray.Client.Reporting;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.ExamOrders;
using NasimXray.Shared.Dtos.ExamTypes;
using NasimXray.Shared.Dtos.Patients;
using NasimXray.Shared.Dtos.Reports;
using NasimXray.Shared.Enums;

namespace NasimXray.Client.Views;

// The radiologist's report for one exam: a Word-like editor on an A4 sheet, with the patient and exam details filled in
// from the records, structured measurements in a side panel, auto-save of drafts, and the existing Draft / Finalized /
// Amended workflow (a finalized report is locked unless someone allowed to amend it does so, with a reason).
public partial class ReportEditWindow : Window
{
    private static readonly TimeSpan AutoSaveEvery = TimeSpan.FromSeconds(30);

    private readonly ApiClient _apiClient;
    private readonly ExamOrderDto _order;
    private PatientDto? _patient;
    private readonly Dictionary<int, TextBox> _measurementBoxes = [];
    private List<MeasurementFieldDto> _fieldDefinitions = [];
    private ReportDto? _report;
    private ReportInfo? _info;
    private bool _amendMode;
    private bool _loaded;
    private bool _dirty;
    private bool _saving;
    private bool _closeAfterSave;
    private readonly DispatcherTimer _autoSave;

    public ReportEditWindow(ApiClient apiClient, ExamOrderDto order)
    {
        InitializeComponent();
        _apiClient = apiClient;
        _order = order;

        HeaderText.Text = order.ExamTypeName;
        SubHeaderText.Text = $"{order.PatientName}  •  {order.Modality}";

        Editor.Api = apiClient;
        Editor.RadiologistName = SessionService.Current?.FullName;
        Editor.ContentChanged += (_, _) => MarkDirty();
        Editor.LayoutChanged += (_, _) => MarkDirty();

        _autoSave = new DispatcherTimer { Interval = AutoSaveEvery };
        _autoSave.Tick += async (_, _) => await AutoSaveAsync();
        Closing += Window_Closing;
        Closed += (_, _) => _autoSave.Stop();

        SetStatus(null);
        _ = LoadAsync();
    }

    private string Res(string key) => (string)FindResource(key);

    // ---- loading --------------------------------------------------------------------------------------------------

    private async Task LoadAsync()
    {
        try
        {
            var examTypes = await _apiClient.GetExamTypesAsync();
            _fieldDefinitions = examTypes.FirstOrDefault(t => t.Id == _order.ExamTypeId)?.MeasurementFields ?? [];

            _patient = await _apiClient.GetPatientAsync(_order.PatientId);
            _report = await _apiClient.GetReportAsync(_order.Id);

            BuildMeasurementInputs();
            PopulateMeasurements();

            _info = new ReportInfo { Patient = _patient, Order = _order };
            UpdateInfo();
            Editor.SetInfo(_info);
            LoadDocument();

            RefreshHistory();
            _loaded = true;
            _dirty = false;
            ApplyUiState();
            _autoSave.Start();

            SetStatus(_report is null ? Res("Rte.NewReportHint") : null);
        }
        catch (ApiException ex)
        {
            DialogHelper.ShowApiError(this, ex);
        }
    }

    // The stored formatted body when there is one; otherwise a report written as plain text before the editor existed
    // is converted (nothing is lost); otherwise a blank page.
    private void LoadDocument()
    {
        var layout = ReportLayout.FromJson(_report?.LayoutJson);
        System.Windows.Documents.FlowDocument? document = null;

        if (!string.IsNullOrWhiteSpace(_report?.ContentXaml))
        {
            document = ReportDocumentIO.TryLoad(_report!.ContentXaml, out var error);
            if (document is null)
                MessageBox.Show(this, Res("Rte.ReportUnreadable") + (error is null ? "" : "\n\n" + error), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        if (document is null && _report is not null && (!string.IsNullOrWhiteSpace(_report.Findings) || !string.IsNullOrWhiteSpace(_report.Impression)))
            document = ReportDocumentIO.FromLegacy(_report.Findings, _report.Impression, Res("Report.Findings"), Res("Report.Impression"));

        Editor.SetDocument(document ?? ReportDocumentIO.CreateBlank(), layout);
    }

    private void BuildMeasurementInputs()
    {
        _measurementBoxes.Clear();
        var panel = new StackPanel();

        foreach (var field in _fieldDefinitions.OrderBy(f => f.DisplayOrder))
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(new TextBlock
            {
                Text = field.Unit is null ? field.Label : $"{field.Label} ({field.Unit})",
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 3),
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
            });

            var box = new TextBox { Style = (Style)FindResource("ModernTextBox"), FlowDirection = FlowDirection.LeftToRight };
            box.TextChanged += (_, _) => OnMeasurementChanged();
            _measurementBoxes[field.Id] = box;
            row.Children.Add(box);
            panel.Children.Add(row);
        }

        MeasurementsPanel.Items.Clear();
        MeasurementsPanel.Items.Add(panel);
        MeasurementsSection.Visibility = _fieldDefinitions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PopulateMeasurements()
    {
        foreach (var (fieldId, box) in _measurementBoxes)
            box.Text = _report?.Measurements.FirstOrDefault(m => m.FieldDefinitionId == fieldId)?.Value;
    }

    private void RefreshHistory()
    {
        HistoryPanel.Items.Clear();
        if (_report is null || _report.Amendments.Count == 0)
        {
            HistorySection.Visibility = Visibility.Collapsed;
            UpdateSidePanelVisibility();
            return;
        }

        HistorySection.Visibility = Visibility.Visible;
        foreach (var amendment in _report.Amendments)
        {
            var entry = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            entry.Children.Add(new TextBlock
            {
                Text = $"{Helpers.CalendarFormat.Format(amendment.AmendedAt, "datetime")} — {amendment.AmendedByName}",
                FontSize = 11, FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
            });
            entry.Children.Add(new TextBlock
            {
                Text = amendment.Reason, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("TextPrimaryBrush"),
            });
            HistoryPanel.Items.Add(entry);
        }
        UpdateSidePanelVisibility();
    }

    // The side panel holds the measurements and the amendment history; with neither there is nothing to put in it.
    private void UpdateSidePanelVisibility()
    {
        var hasContent = MeasurementsSection.Visibility == Visibility.Visible || HistorySection.Visibility == Visibility.Visible;
        NoDetailsText.Visibility = hasContent ? Visibility.Collapsed : Visibility.Visible;
        PanelToggle.Visibility = hasContent ? Visibility.Visible : Visibility.Collapsed;
        SidePanel.Visibility = hasContent ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PanelToggle_Click(object sender, RoutedEventArgs e) =>
        SidePanel.Visibility = SidePanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    // ---- header data, state ---------------------------------------------------------------------------------------

    private void UpdateInfo()
    {
        if (_info is null) return;
        _info.ReportedByName = _report?.ReportedByName ?? SessionService.Current?.FullName;
        _info.IsFinalized = _report?.IsFinalized == true;
        _info.Measurements = _fieldDefinitions.OrderBy(f => f.DisplayOrder)
            .Where(f => _measurementBoxes.TryGetValue(f.Id, out var box) && !string.IsNullOrWhiteSpace(box.Text))
            .Select(f => (f.Unit is null ? f.Label : $"{f.Label} ({f.Unit})", _measurementBoxes[f.Id].Text.Trim()))
            .ToList();
    }

    private void OnMeasurementChanged()
    {
        if (!_loaded) return;
        UpdateInfo();
        Editor.RefreshHeader();
        MarkDirty();
    }

    private void ApplyUiState()
    {
        var isFinalized = _report?.IsFinalized == true;
        var canEdit = SessionService.Can(Permission.CreateReport);
        var canFinalize = SessionService.Can(Permission.FinalizeReport);
        var canAmend = SessionService.Can(Permission.AmendReport);

        // Read-only for anyone who can't write the report (e.g. technicians), and for a locked report
        // unless an authorised user has started an amendment.
        var editable = _amendMode || (!isFinalized && canEdit);

        Editor.IsReadOnly = !editable;
        foreach (var box in _measurementBoxes.Values) box.IsReadOnly = !editable;

        FinalizedBanner.Visibility = isFinalized && !_amendMode ? Visibility.Visible : Visibility.Collapsed;
        AmendReasonPanel.Visibility = _amendMode ? Visibility.Visible : Visibility.Collapsed;

        SaveDraftButton.Visibility = !isFinalized && canEdit ? Visibility.Visible : Visibility.Collapsed;
        FinalizeButton.Visibility = !isFinalized && canFinalize ? Visibility.Visible : Visibility.Collapsed;
        AmendReasonPanelToggle.Visibility = isFinalized && !_amendMode && canAmend ? Visibility.Visible : Visibility.Collapsed;
        SubmitAmendButton.Visibility = _amendMode && canAmend ? Visibility.Visible : Visibility.Collapsed;

        if (_amendMode)
            SetBadge(Res("Rte.StatusAmending"), "WarningBrush");
        else if (isFinalized)
            SetBadge(Res("Rte.StatusFinalized"), "SuccessBrush");
        else
            SetBadge(Res(_report is null ? "Rte.StatusNew" : "Rte.StatusDraft"), "AccentBrush");

        UpdateInfo();
        Editor.RefreshHeader();
        UpdateSidePanelVisibility();
    }

    private void SetBadge(string text, string brushKey)
    {
        StatusBadgeText.Text = text;
        StatusBadgeText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
    }

    private void SetStatus(string? text) => SaveStateText.Text = text ?? string.Empty;

    private void MarkDirty()
    {
        if (!_loaded) return;
        _dirty = true;
        SetStatus(Res("Rte.Unsaved"));
    }

    // ---- saving ---------------------------------------------------------------------------------------------------

    private List<MeasurementValueRequest> CollectMeasurements() =>
        _measurementBoxes.Select(kv => new MeasurementValueRequest { FieldDefinitionId = kv.Key, Value = kv.Value.Text }).ToList();

    private ReportSaveRequest BuildSaveRequest(bool auto) => new()
    {
        // The plain text of the whole report: kept alongside the formatted body for search and for anything that reads it.
        Findings = Editor.GetPlainText(),
        Impression = null,
        ContentXaml = Editor.GetDocumentXaml(),
        LayoutJson = Editor.Layout.ToJson(),
        Measurements = CollectMeasurements(),
        RowVersion = _report?.RowVersion,
        AutoSave = auto,
    };

    private bool HasAnythingToSave => _report is not null || !Editor.IsEmpty || _measurementBoxes.Values.Any(b => !string.IsNullOrWhiteSpace(b.Text));

    private async Task AutoSaveAsync()
    {
        if (!_loaded || !_dirty || _saving || _amendMode || Editor.IsReadOnly || _report?.IsFinalized == true) return;
        if (!SessionService.Can(Permission.CreateReport) || !HasAnythingToSave) return;

        _saving = true;
        try
        {
            _report = await _apiClient.SaveReportDraftAsync(_order.Id, BuildSaveRequest(auto: true));
            _dirty = false;
            SetStatus(string.Format(CultureInfo.InvariantCulture, Res("Rte.AutoSaved"), DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture)));
            ApplyUiState();
        }
        catch (ApiException)
        {
            // Never interrupt the radiologist's typing: the Save button reports the problem properly when pressed.
            SetStatus(Res("Rte.AutoSaveFailed"));
        }
        finally
        {
            _saving = false;
        }
    }

    // Returns true when the draft is stored (or there was nothing to store).
    private async Task<bool> SaveAsync(bool showMessage)
    {
        if (_saving) return false;
        _saving = true;
        try
        {
            _report = await _apiClient.SaveReportDraftAsync(_order.Id, BuildSaveRequest(auto: false));
            _dirty = false;
            SetStatus(string.Format(CultureInfo.InvariantCulture, Res("Rte.SavedAt"), DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture)));
            ApplyUiState();
            if (showMessage)
                MessageBox.Show(this, Res("Report.Saved"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }
        catch (ApiException ex)
        {
            DialogHelper.ShowApiError(this, ex);
            return false;
        }
        finally
        {
            _saving = false;
        }
    }

    private async void SaveDraft_Click(object sender, RoutedEventArgs e) => await SaveAsync(showMessage: false);

    private async void SaveCommand_Executed(object sender, System.Windows.Input.ExecutedRoutedEventArgs e)
    {
        if (_report?.IsFinalized == true && !_amendMode) return;
        if (_amendMode) return; // an amendment is stored with its reason by the Amend button
        if (!SessionService.Can(Permission.CreateReport)) return;
        await SaveAsync(showMessage: false);
    }

    private async void Finalize_Click(object sender, RoutedEventArgs e)
    {
        if (Editor.IsEmpty)
        {
            MessageBox.Show(this, Res("Rte.CannotFinalizeEmpty"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (MessageBox.Show(this, Res("Report.ConfirmFinalize"), Res("App.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        // Save the current text first so Finalize always locks in what is on screen.
        if (!await SaveAsync(showMessage: false)) return;

        try
        {
            _report = await _apiClient.FinalizeReportAsync(_order.Id, new ReportFinalizeRequest { RowVersion = _report!.RowVersion });
            _dirty = false;
            RefreshHistory();
            ApplyUiState();
            SetStatus(null);
            MessageBox.Show(this, Res("Report.FinalizedMessage"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (ApiException ex)
        {
            DialogHelper.ShowApiError(this, ex);
        }
    }

    private void AmendToggle_Click(object sender, RoutedEventArgs e)
    {
        _amendMode = true;
        ApplyUiState();
        Editor.Focus_();
    }

    private async void SubmitAmend_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AmendReasonBox.Text))
        {
            MessageBox.Show(this, Res("Report.AmendReasonRequired"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (Editor.IsEmpty)
        {
            MessageBox.Show(this, Res("Rte.CannotFinalizeEmpty"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            _report = await _apiClient.AmendReportAsync(_order.Id, new ReportAmendRequest
            {
                Findings = Editor.GetPlainText(),
                Impression = null,
                ContentXaml = Editor.GetDocumentXaml(),
                LayoutJson = Editor.Layout.ToJson(),
                Measurements = CollectMeasurements(),
                Reason = AmendReasonBox.Text.Trim(),
                RowVersion = _report!.RowVersion,
            });

            _amendMode = false;
            _dirty = false;
            AmendReasonBox.Clear();
            RefreshHistory();
            ApplyUiState();
            SetStatus(null);
            MessageBox.Show(this, Res("Report.AmendedMessage"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (ApiException ex)
        {
            DialogHelper.ShowApiError(this, ex);
        }
    }

    // ---- preview / print ------------------------------------------------------------------------------------------

    private void Preview_Click(object sender, RoutedEventArgs e) => OpenPreview();
    private void PreviewCommand_Executed(object sender, System.Windows.Input.ExecutedRoutedEventArgs e) => OpenPreview();

    private void OpenPreview()
    {
        if (_info is null || _patient is null)
        {
            MessageBox.Show(this, Res("Report.NothingToPrint"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        UpdateInfo();
        var info = _info;
        var name = $"Report_{_patient.PatientCode ?? _patient.Id.ToString(CultureInfo.InvariantCulture)}_{_order.ExamNumber ?? _order.Id.ToString(CultureInfo.InvariantCulture)}_{DateTime.Now:yyyyMMdd}";

        // Each use builds a fresh copy of the current text: a paginator consumes the document it is given.
        // The window picks the layout for the paper mode shown in it (our own page or the clinic's pre-printed letterhead).
        var preview = new ReportPreviewWindow((layout, bw, letterhead) => new ReportPaginator(Editor.CloneDocument(), info, layout, bw, letterhead),
            Editor.Layout.Clone(), name) { Owner = this };
        preview.ShowDialog();
        Editor.ReloadPaperSettings(); // the mode may have been switched in the preview
    }

    // ---- closing --------------------------------------------------------------------------------------------------

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_closeAfterSave || !_dirty || !_loaded || Editor.IsReadOnly || _amendMode) return;
        if (!SessionService.Can(Permission.CreateReport) || !HasAnythingToSave) return;

        e.Cancel = true; // decide first; closing again below once the choice is made
        var answer = MessageBox.Show(this, Res("Rte.SaveBeforeClose"), Res("App.Title"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Cancel) return;

        if (answer == MessageBoxResult.Yes && !await SaveAsync(showMessage: false)) return;

        _closeAfterSave = true;
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
