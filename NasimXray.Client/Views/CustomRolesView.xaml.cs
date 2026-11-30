using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.Roles;

namespace NasimXray.Client.Views;

public partial class CustomRolesView : UserControl
{
    private readonly ApiClient _apiClient;

    public CustomRolesView(ApiClient apiClient)
    {
        InitializeComponent();
        _apiClient = apiClient;
        _ = LoadAsync();
        Helpers.LiveRefresh.Attach(this, () => LoadAsync(quiet: true));
    }

    // quiet = a background refresh (see LiveRefresh): no error dialog, and the grid is left alone when nothing changed.
    private async Task LoadAsync(bool quiet = false)
    {
        try
        {
            var items = await _apiClient.GetCustomRolesAsync();
            Helpers.LiveRefresh.SetItems(Grid, items, x => x.Id, keepView: quiet);
        }
        catch (ApiException ex)
        {
            if (!quiet) DialogHelper.ShowApiError(Window.GetWindow(this), ex);
        }
    }

    private async void New_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new CustomRoleEditDialog(_apiClient) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await LoadAsync();
    }

    private async void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Grid.SelectedItem is not CustomRoleDto role) return;
        var dialog = new CustomRoleEditDialog(_apiClient, role) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await LoadAsync();
    }
}
