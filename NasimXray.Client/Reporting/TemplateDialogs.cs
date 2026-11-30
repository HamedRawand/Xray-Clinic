using System.Windows;
using System.Windows.Controls;
using NasimXray.Client.Helpers;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.Reports;

namespace NasimXray.Client.Reporting;

// Two small windows for the radiologist's own templates: save the current report as one, and manage the saved ones.
public static class TemplateDialogs
{
    private static string Res(string key) => (string)Application.Current.FindResource(key);

    private static Window NewWindow(Window? owner, string titleKey, double width)
    {
        return new Window
        {
            Title = Res(titleKey),
            Owner = owner,
            Width = width,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            FlowDirection = AppSessionProxy.Instance.FlowDirection,
            Background = (System.Windows.Media.Brush)Application.Current.FindResource("PrimaryBrush"),
        };
    }

    private static TextBlock Label(string key) => new()
    {
        Text = Res(key), FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4),
        Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("TextSecondaryBrush"),
    };

    // Name, description and sharing for a template. existing != null edits those three fields of a saved template.
    public static (string Name, string? Description, bool Shared)? AskDetails(Window? owner, ReportTemplateDto? existing, string suggestedName = "")
    {
        var window = NewWindow(owner, existing is null ? "Rte.SaveTemplateTitle" : "Rte.EditTemplateTitle", 440);
        (string, string?, bool)? result = null;

        var name = new TextBox { Style = (Style)Application.Current.FindResource("ModernTextBox"), MaxLength = 150, Text = existing?.Name ?? suggestedName };
        var description = new TextBox
        {
            Style = (Style)Application.Current.FindResource("ModernTextBox"), MaxLength = 300, Height = 64, TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = false, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8), Text = existing?.Description ?? string.Empty,
        };
        var shared = new CheckBox { Content = Res("Rte.ShareTemplate"), IsChecked = existing?.IsShared ?? false, Margin = new Thickness(0, 12, 0, 0) };
        var hint = new TextBlock
        {
            Text = Res("Rte.TemplateTokensHint"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("TextMutedBrush"),
        };
        var error = new TextBlock { FontSize = 12, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("DangerBrush") };

        var save = new Button { Content = Res("Rte.Save"), Style = (Style)Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(24, 0, 24, 0), IsDefault = true };
        var cancel = new Button { Content = Res("Rte.Cancel"), Style = (Style)Application.Current.FindResource("SecondaryButton"), Padding = new Thickness(20, 0, 20, 0), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
        save.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                error.Text = Res("Rte.TemplateNameRequired");
                error.Visibility = Visibility.Visible;
                return;
            }
            result = (name.Text.Trim(), string.IsNullOrWhiteSpace(description.Text) ? null : description.Text.Trim(), shared.IsChecked == true);
            window.DialogResult = true;
        };

        window.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                Label("Rte.TemplateName"), name,
                new TextBlock { Height = 10 },
                Label("Rte.TemplateDescription"), description,
                shared, hint, error,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { cancel, save } },
            },
        };
        window.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
        window.ShowDialog();
        return result;
    }

    private sealed class BuiltInRow
    {
        public required string Key { get; init; }
        public required string Title { get; init; }
        public ReportTemplateDto? Custom { get; set; }
        public string Label =>
            $"{Title}   —   {(Custom is null ? Res("Rte.StatusOriginal") : Custom.IsHidden ? Res("Rte.StatusHidden") : string.Format(Res("Rte.StatusCustomized"), Custom.OwnerName))}";
    }

    // The program's built-in templates (Radiology, X-ray, ...): replace one with the open report's text for every PC of
    // the clinic, restore the original, or hide it from the menu. Any radiologist may do this.
    public static async Task ManageBuiltInsAsync(Window? owner, ApiClient api, bool isDari, Func<(string ContentXaml, string LayoutJson)> currentReport, Action? changed)
    {
        var rows = ReportTemplates.All.Select(b => new BuiltInRow { Key = b.Key, Title = isDari ? b.TitleDari : b.TitleEn }).ToList();

        async Task<bool> LoadAsync()
        {
            try
            {
                var overrides = (await api.GetReportTemplatesAsync()).Where(t => t.BuiltInKey is not null).ToDictionary(t => t.BuiltInKey!);
                foreach (var row in rows) row.Custom = overrides.GetValueOrDefault(row.Key);
                return true;
            }
            catch (ApiException ex)
            {
                DialogHelper.ShowApiError(owner ?? Application.Current.MainWindow, ex);
                return false;
            }
        }

        if (!await LoadAsync()) return;

        var window = NewWindow(owner, "Rte.CustomizeBuiltInsTitle", 560);
        var list = new ListBox { Height = 200, DisplayMemberPath = nameof(BuiltInRow.Label), BorderBrush = (System.Windows.Media.Brush)Application.Current.FindResource("InputBorderBrush") };
        var intro = new TextBlock
        {
            Text = Res("Rte.CustomizeBuiltInsIntro"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("TextMutedBrush"),
        };

        void Refresh()
        {
            var keep = list.SelectedIndex;
            list.ItemsSource = null;
            list.ItemsSource = rows;
            list.SelectedIndex = keep;
        }

        Button MakeButton(string key, Func<BuiltInRow, Task> action, bool primary = false)
        {
            var button = new Button
            {
                Content = Res(key), Margin = new Thickness(0, 0, 8, 6), Padding = new Thickness(14, 0, 14, 0),
                Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "SecondaryButton"),
            };
            button.Click += async (_, _) =>
            {
                if (list.SelectedItem is not BuiltInRow row) return;
                try
                {
                    await action(row);
                    if (await LoadAsync()) { Refresh(); changed?.Invoke(); }
                }
                catch (ApiException ex)
                {
                    DialogHelper.ShowApiError(window, ex);
                }
            };
            return button;
        }

        var useCurrent = MakeButton("Rte.UseOpenReport", async row =>
        {
            if (MessageBox.Show(window, string.Format(Res("Rte.ConfirmCustomize"), row.Title), Res("App.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var (xaml, layout) = currentReport();
            await api.SaveBuiltInTemplateAsync(row.Key, new ReportTemplateSaveRequest { Name = row.Title, ContentXaml = xaml, LayoutJson = layout, IsShared = true });
        }, primary: true);

        var restore = MakeButton("Rte.RestoreOriginal", async row =>
        {
            if (row.Custom is null) return;
            if (MessageBox.Show(window, string.Format(Res("Rte.ConfirmRestore"), row.Title), Res("App.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await api.RestoreBuiltInTemplateAsync(row.Key);
        });

        var hide = MakeButton("Rte.HideShow", row => api.SetBuiltInTemplateHiddenAsync(row.Key, hidden: row.Custom?.IsHidden != true));

        var close = new Button { Content = Res("Rte.Close"), Style = (Style)Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(24, 0, 24, 0), IsCancel = true, IsDefault = true };
        close.Click += (_, _) => window.Close();

        window.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                intro, list,
                new WrapPanel { Margin = new Thickness(0, 12, 0, 0), Children = { useCurrent, restore, hide } },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { close } },
            },
        };
        Refresh();
        window.ShowDialog();
    }

    // The signed-in radiologist's own templates: rename, share, replace with the current report, delete.
    public static async Task ManageAsync(Window? owner, ApiClient api, Func<(string ContentXaml, string LayoutJson)> currentReport, Action? changed)
    {
        List<ReportTemplateDto> mine;
        try
        {
            mine = (await api.GetReportTemplatesAsync()).Where(t => t.IsMine && t.BuiltInKey is null).ToList();
        }
        catch (ApiException ex)
        {
            DialogHelper.ShowApiError(owner ?? Application.Current.MainWindow, ex);
            return;
        }

        var window = NewWindow(owner, "Rte.ManageTemplatesTitle", 520);
        var list = new ListBox { Height = 240, DisplayMemberPath = nameof(ReportTemplateDto.Name), BorderBrush = (System.Windows.Media.Brush)Application.Current.FindResource("InputBorderBrush") };
        var details = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), MinHeight = 34,
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("TextMutedBrush") };
        var empty = new TextBlock { Text = Res("Rte.NoOwnTemplates"), FontSize = 12, Margin = new Thickness(0, 0, 0, 8),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("TextMutedBrush") };

        void Refresh(ReportTemplateDto? select = null)
        {
            list.ItemsSource = null;
            list.ItemsSource = mine;
            list.SelectedItem = select;
            empty.Visibility = mine.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        list.SelectionChanged += (_, _) =>
            details.Text = list.SelectedItem is ReportTemplateDto t
                ? $"{(t.IsShared ? Res("Rte.SharedWithAll") : Res("Rte.OnlyYou"))}{(string.IsNullOrWhiteSpace(t.Description) ? "" : "  ·  " + t.Description)}"
                : string.Empty;

        Button MakeButton(string key, Func<ReportTemplateDto, Task> action, bool primary = false)
        {
            var button = new Button
            {
                Content = Res(key), Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(14, 0, 14, 0),
                Style = (Style)Application.Current.FindResource(primary ? "PrimaryButton" : "SecondaryButton"),
            };
            button.Click += async (_, _) =>
            {
                if (list.SelectedItem is not ReportTemplateDto selected) return;
                try
                {
                    await action(selected);
                    changed?.Invoke();
                }
                catch (ApiException ex)
                {
                    DialogHelper.ShowApiError(window, ex);
                }
            };
            return button;
        }

        var rename = MakeButton("Rte.EditTemplate", async t =>
        {
            if (AskDetails(window, t) is not { } d) return;
            var saved = await api.UpdateReportTemplateAsync(t.Id, new ReportTemplateSaveRequest
            {
                Name = d.Name, Description = d.Description, IsShared = d.Shared, ContentXaml = t.ContentXaml, LayoutJson = t.LayoutJson,
            });
            mine[mine.FindIndex(x => x.Id == t.Id)] = saved;
            Refresh(saved);
        });

        var replace = MakeButton("Rte.ReplaceTemplateContent", async t =>
        {
            if (MessageBox.Show(window, Res("Rte.ConfirmReplaceTemplate"), Res("App.Title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var (xaml, layout) = currentReport();
            var saved = await api.UpdateReportTemplateAsync(t.Id, new ReportTemplateSaveRequest
            {
                Name = t.Name, Description = t.Description, IsShared = t.IsShared, ContentXaml = xaml, LayoutJson = layout,
            });
            mine[mine.FindIndex(x => x.Id == t.Id)] = saved;
            Refresh(saved);
        });

        var delete = MakeButton("Rte.DeleteTemplate", async t =>
        {
            if (MessageBox.Show(window, string.Format(Res("Rte.ConfirmDeleteTemplate"), t.Name), Res("App.Title"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await api.DeleteReportTemplateAsync(t.Id);
            mine.Remove(t);
            Refresh();
        });

        var close = new Button { Content = Res("Rte.Close"), Style = (Style)Application.Current.FindResource("PrimaryButton"), Padding = new Thickness(24, 0, 24, 0), IsCancel = true, IsDefault = true };
        close.Click += (_, _) => window.Close();

        window.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Children =
            {
                empty, list, details,
                new WrapPanel { Margin = new Thickness(0, 12, 0, 0), Children = { rename, replace, delete } },
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { close } },
            },
        };
        Refresh();
        window.ShowDialog();
    }
}
