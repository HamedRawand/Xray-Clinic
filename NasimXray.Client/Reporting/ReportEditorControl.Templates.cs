using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.Reports;

namespace NasimXray.Client.Reporting;

// The Templates menu: built-in report layouts, the radiologist's own saved ones, and saving the current text as a new one.
public partial class ReportEditorControl
{
    // Name of the radiologist the signature tokens are filled with (set by the window).
    public string? RadiologistName { get; set; }

    private async void Templates_Click(object sender, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        List<ReportTemplateDto> saved = [];
        if (Api is not null)
        {
            try { saved = await Api.GetReportTemplatesAsync(); }
            catch (ApiException) { /* the built-in templates still work without the server's list */ }
        }

        var isDari = Helpers.AppSession.Language == Helpers.AppLanguage.Dari;
        var menu = new ContextMenu { PlacementTarget = TemplatesButton, Placement = PlacementMode.Bottom };

        // A built-in can be replaced by the clinic's own version (stored on the server) or hidden: see Customize built-in templates.
        var overrides = saved.Where(t => t.BuiltInKey is not null).ToDictionary(t => t.BuiltInKey!);
        saved = saved.Where(t => t.BuiltInKey is null).ToList();

        menu.Items.Add(Header(Res("Rte.BuiltInTemplates")));
        foreach (var template in ReportTemplates.All)
        {
            overrides.TryGetValue(template.Key, out var custom);
            if (custom?.IsHidden == true) continue;

            var customized = !string.IsNullOrEmpty(custom?.ContentXaml);
            var item = new MenuItem { Header = (isDari ? template.TitleDari : template.TitleEn) + (customized ? "  ★" : string.Empty) };
            if (customized) item.ToolTip = Res("Rte.CustomizedTip");
            var captured = template;
            item.Click += (_, _) =>
            {
                if (customized) ApplySaved(custom!);
                else ApplyTemplate(captured.Build(isDari), null);
            };
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(Header(Res("Rte.MyTemplates")));
        if (saved.Count == 0)
            menu.Items.Add(new MenuItem { Header = Res("Rte.NoSavedTemplates"), IsEnabled = false });
        foreach (var template in saved)
        {
            var label = template.IsMine ? template.Name : $"{template.Name}  ({template.OwnerName})";
            var item = new MenuItem { Header = label, ToolTip = template.Description };
            var captured = template;
            item.Click += (_, _) => ApplySaved(captured);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var builtIns = new MenuItem { Header = Res("Rte.CustomizeBuiltIns"), IsEnabled = Api is not null };
        builtIns.Click += async (_, _) =>
            await TemplateDialogs.ManageBuiltInsAsync(owner, Api!, isDari, GetTemplateContent, null);
        menu.Items.Add(builtIns);
        var save = new MenuItem { Header = Res("Rte.SaveAsTemplate"), IsEnabled = Api is not null };
        save.Click += async (_, _) => await SaveAsTemplateAsync(owner);
        menu.Items.Add(save);
        var manage = new MenuItem { Header = Res("Rte.ManageTemplates"), IsEnabled = Api is not null };
        manage.Click += async (_, _) =>
            await TemplateDialogs.ManageAsync(owner, Api!, GetTemplateContent, null);
        menu.Items.Add(manage);

        menu.IsOpen = true;
    }

    private static MenuItem Header(string text) => new()
    {
        Header = text, IsEnabled = false, FontWeight = FontWeights.SemiBold,
    };

    private void ApplySaved(ReportTemplateDto template)
    {
        var document = ReportDocumentIO.TryLoad(template.ContentXaml, out var error);
        if (document is null)
        {
            MessageBox.Show(Window.GetWindow(this), Res("Rte.TemplateUnreadable") + (error is null ? "" : "\n\n" + error), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ApplyTemplate(document, ReportLayout.FromJson(template.LayoutJson));
    }

    // Replaces the report text with the template. Asks first when there is text to lose.
    private void ApplyTemplate(System.Windows.Documents.FlowDocument document, ReportLayout? layout)
    {
        if (EditorBox.IsReadOnly) return;
        if (!IsEmpty && MessageBox.Show(Window.GetWindow(this), Res("Rte.ConfirmApplyTemplate"), Res("App.Title"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        if (_info is not null) ReportTemplates.FillTokens(document, _info, RadiologistName);
        SetDocument(document, layout ?? _layout);
        ContentChanged?.Invoke(this, EventArgs.Empty);
        if (layout is not null) LayoutChanged?.Invoke(this, EventArgs.Empty);
        EditorBox.Focus();
    }

    private async Task SaveAsTemplateAsync(Window? owner)
    {
        if (Api is null) return;
        if (IsEmpty)
        {
            MessageBox.Show(owner, Res("Rte.NothingToSaveAsTemplate"), Res("App.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var suggested = _info?.Order.ExamTypeName ?? string.Empty;
        if (TemplateDialogs.AskDetails(owner, null, suggested) is not { } details) return;

        try
        {
            var (xaml, layoutJson) = GetTemplateContent();
            await Api.CreateReportTemplateAsync(new ReportTemplateSaveRequest
            {
                Name = details.Name,
                Description = details.Description,
                IsShared = details.Shared,
                ContentXaml = xaml,
                LayoutJson = layoutJson,
            });
            PageInfoText.Text = Res("Rte.TemplateSaved");
        }
        catch (ApiException ex)
        {
            DialogHelper.ShowApiError(owner ?? Application.Current.MainWindow, ex);
        }
    }
}
