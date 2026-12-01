using System.Windows;
using NasimXray.Client.Services;

namespace NasimXray.Client.Views;

public partial class LoginWindow : Window
{
    private ClientSettings _settings;
    private ApiClient? _apiClient;
    private CompatibilityResult? _compat;

    public LoginWindow()
    {
        InitializeComponent();
        _settings = ClientSettings.Load();
        RefreshServerAddressText();
        RefreshVersionText();

        if (string.IsNullOrWhiteSpace(_settings.ServerBaseUrl))
        {
            Loaded += (_, _) => OpenServerSettings();
        }
        else
        {
            Loaded += (_, _) => { RefreshClinicInfo(); _ = RunCompatibilityCheckAsync(); };
        }
    }

    // Fetches the clinic's name/logo from the server (public endpoint) so the sign-in screen shows the right clinic.
    private void RefreshClinicInfo() =>
        _ = ClinicInfoService.RefreshAsync(_settings.ServerBaseUrl, _settings.ServerCertificateThumbprint);

    private void RefreshServerAddressText()
    {
        ServerAddressText.Text = string.IsNullOrWhiteSpace(_settings.ServerBaseUrl)
            ? (string)FindResource("Login.ServerNotConfigured")
            : $"{(string)FindResource("Login.ServerPrefix")}{_settings.ServerBaseUrl}";
    }

    private void OpenServerSettings()
    {
        var dialog = new ServerSettingsWindow(_settings.ServerBaseUrl, _settings.ServerCertificateThumbprint) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.SavedServerUrl is not null)
        {
            _settings.ServerBaseUrl = dialog.SavedServerUrl;
            _settings.ServerCertificateThumbprint = dialog.SavedCertThumbprint;
            _settings.Save();
            RefreshServerAddressText();
            RefreshClinicInfo();
            _ = RunCompatibilityCheckAsync();
        }
    }

    private void ServerSettings_Click(object sender, RoutedEventArgs e) => OpenServerSettings();

    private void RefreshVersionText() =>
        VersionText.Text = $"{(string)FindResource("Login.VersionPrefix")}{UpdateService.CurrentVersionText()}";

    private void LanguageToggle_Click(object sender, RoutedEventArgs e)
    {
        LanguageService.Toggle();
        _settings.Language = Helpers.AppSession.Language.ToString();
        _settings.Save();
        RefreshServerAddressText();
        RefreshVersionText();
        ApplyCompatibility(_compat);
    }

    // Asks the server which version it is: a server this PC cannot work with (or a PC the server cannot work with) blocks sign-in
    // with a plain message; a server that is merely older than this PC's version only warns.
    private async Task RunCompatibilityCheckAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.ServerBaseUrl)) { ApplyCompatibility(null); return; }
        ApplyCompatibility(await CompatibilityService.CheckAsync(_settings.ServerBaseUrl, _settings.ServerCertificateThumbprint));
    }

    internal void ApplyCompatibility(CompatibilityResult? result)
    {
        _compat = result;
        var message = result is null ? null : CompatibilityService.Describe(result, key => (string)FindResource(key));
        CompatBanner.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        if (message is null || result is null)
        {
            SignInButton.IsEnabled = true;
            return;
        }

        var hard = CompatibilityService.Blocks(result.Status);
        CompatText.Text = message;
        CompatBanner.Background = (System.Windows.Media.Brush)FindResource(hard ? "BadgeDangerBg" : "BadgeWarnBg");
        CompatText.Foreground = (System.Windows.Media.Brush)FindResource(hard ? "BadgeDangerFg" : "BadgeWarnFg");
        CompatUpdateButton.Visibility = result.Status == NasimXray.Shared.CompatibilityStatus.ClientTooOld ? Visibility.Visible : Visibility.Collapsed;
        SignInButton.IsEnabled = !hard;
    }

    private async void CompatUpdate_Click(object sender, RoutedEventArgs e)
    {
        CompatUpdateButton.IsEnabled = false;
        try
        {
            await ManualUpdateCheck.RunAsync(this, (message, error) =>
            {
                if (message is null) { ErrorText.Visibility = Visibility.Collapsed; return; }
                ShowError(message);
            });
        }
        finally
        {
            CompatUpdateButton.IsEnabled = true;
        }
    }

    private async void SignInButton_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(_settings.ServerBaseUrl))
        {
            ShowError((string)FindResource("Login.ConfigureServerFirst"));
            return;
        }

        // Ask the server again right now (it may have been updated since the window opened).
        await RunCompatibilityCheckAsync();
        if (CompatibilityService.Blocks(_compat?.Status ?? NasimXray.Shared.CompatibilityStatus.Unknown)) return;

        var username = UsernameBox.Text.Trim();
        var password = PasswordBox.Password;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ShowError((string)FindResource("Login.EnterCredentials"));
            return;
        }

        SignInButton.IsEnabled = false;
        try
        {
            _apiClient = new ApiClient(_settings.ServerBaseUrl, _settings.ServerCertificateThumbprint);
            var login = await _apiClient.LoginAsync(username, password);

            _apiClient.SetSession(login.AccessToken, login.RefreshToken);
            SessionService.Start(login);

            if (login.MustChangePassword)
            {
                var changePassword = new ChangePasswordDialog(_apiClient, required: true) { Owner = this };
                if (changePassword.ShowDialog() != true)
                {
                    // User could not/would not complete the forced change — abandon this login attempt.
                    SessionService.End();
                    _apiClient.ClearSession();
                    return;
                }
            }

            var main = new MainWindow(_apiClient);
            Application.Current.MainWindow = main;
            main.Show();
            Close();
        }
        catch (ApiException ex)
        {
            ShowError((string)FindResource($"Api.{ex.Reason}"));
        }
        finally
        {
            SignInButton.IsEnabled = !CompatibilityService.Blocks(_compat?.Status ?? NasimXray.Shared.CompatibilityStatus.Unknown);
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
