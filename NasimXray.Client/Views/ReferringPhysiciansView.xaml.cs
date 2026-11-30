using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.ReferringPhysicians;

namespace NasimXray.Client.Views;

public partial class ReferringPhysiciansView : UserControl
{
    private readonly ApiClient _apiClient;

    public ReferringPhysiciansView(ApiClient apiClient)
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
            var items = await _apiClient.GetReferringPhysiciansAsync(includeInactive: true);
            Helpers.LiveRefresh.SetItems(Grid, items, x => x.Id, keepView: quiet);
        }
        catch (ApiException ex)
        {
            if (!quiet) DialogHelper.ShowApiError(Window.GetWindow(this), ex);
        }
    }

    // The Print button works on the selected row.
    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        PrintButton.IsEnabled = Grid.SelectedItem is ReferringPhysicianDto;

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedItem is ReferringPhysicianDto physician)
            PhysicianPrinter.ShowPrintMenu(PrintButton, Window.GetWindow(this), physician);
    }

    private async void New_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ReferringPhysicianEditDialog(_apiClient) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await LoadAsync();
    }

    private async void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Grid.SelectedItem is not ReferringPhysicianDto physician) return;
        var dialog = new ReferringPhysicianEditDialog(_apiClient, physician) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() == true)
            await LoadAsync();
    }
}
