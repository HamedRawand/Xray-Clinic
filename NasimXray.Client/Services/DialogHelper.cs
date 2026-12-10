using System.Windows;

namespace NasimXray.Client.Services;

public static class DialogHelper
{
    public static void ShowApiError(Window owner, ApiException ex)
    {
        // The server's own explanation (e.g. "already invoiced") is more useful than the generic text.
        var message = ApiErrorText.For(owner, ex);
        MessageBox.Show(owner, message, (string)owner.FindResource("App.Title"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
