using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using NasimXray.Client.Services;
using NasimXray.Client.Views;
using NasimXray.Shared.Enums;

namespace NasimXray.Client;

public partial class MainWindow : Window
{
    private readonly ApiClient _apiClient;
    private readonly DispatcherTimer _clinicTimer;

    public MainWindow(ApiClient apiClient)
    {
        InitializeComponent();
        _apiClient = apiClient;

        var user = SessionService.Current;
        UserNameText.Text = user?.FullName ?? string.Empty;
        UserRoleText.Text = user?.RoleDisplayName ?? string.Empty;
        UserInitialsText.Text = Initials(user?.FullName);
        VersionNumberRun.Text = UpdateService.CurrentVersionText();

        NavDashboard.Visibility = SessionService.Can(Permission.ViewExamOrders) ? Visibility.Visible : Visibility.Collapsed;
        NavStatistics.Visibility = SessionService.Can(Permission.ViewExamOrders) ? Visibility.Visible : Visibility.Collapsed;
        NavCheckIn.Visibility = SessionService.Can(Permission.ManageExamOrders) && SessionService.Can(Permission.ViewPatients)
            ? Visibility.Visible : Visibility.Collapsed;
        NavExams.Visibility = SessionService.Can(Permission.ViewExamOrders) ? Visibility.Visible : Visibility.Collapsed;
        NavPatients.Visibility = SessionService.Can(Permission.ViewPatients) ? Visibility.Visible : Visibility.Collapsed;
        NavInvoices.Visibility = SessionService.Can(Permission.ViewBilling) ? Visibility.Visible : Visibility.Collapsed;
        NavExamTypes.Visibility = SessionService.Can(Permission.ManageExamTypes) ? Visibility.Visible : Visibility.Collapsed;
        NavReferringPhysicians.Visibility = SessionService.Can(Permission.ManageReferringPhysicians) ? Visibility.Visible : Visibility.Collapsed;
        NavUsers.Visibility = SessionService.Can(Permission.ManageUsers) ? Visibility.Visible : Visibility.Collapsed;
        NavCustomRoles.Visibility = SessionService.Can(Permission.ManageRoles) ? Visibility.Visible : Visibility.Collapsed;
        NavAuditLog.Visibility = SessionService.Can(Permission.ViewAuditLog) ? Visibility.Visible : Visibility.Collapsed;
        NavBackup.Visibility = SessionService.Can(Permission.ManageBackup) ? Visibility.Visible : Visibility.Collapsed;

        NavClinicSettings.Visibility = SessionService.Can(Permission.ManageClinicSettings) ? Visibility.Visible : Visibility.Collapsed;
        // Whoever prints receipts (billing users) sets up the receipt printer of their own PC.
        NavReceiptSettings.Visibility = SessionService.Can(Permission.ViewBilling) ? Visibility.Visible : Visibility.Collapsed;

        // Clinic identity: keep the name/logo current (other PCs may change it), and nudge an admin to set it up once.
        ClinicInfoService.Changed += UpdateSetupBanner;
        UpdateSetupBanner();
        _ = ClinicInfoService.RefreshAsync(_apiClient);
        _clinicTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        _clinicTimer.Tick += async (_, _) => await ClinicInfoService.RefreshAsync(_apiClient);
        _clinicTimer.Start();
        Closed += (_, _) =>
        {
            ClinicInfoService.Changed -= UpdateSetupBanner;
            _clinicTimer.Stop();
        };

        _apiClient.SessionExpired += ApiClient_SessionExpired;

        IdleLockService.Start(_apiClient);
        IdleLockService.SignOutRequested += IdleLockService_SignOutRequested;

        // Admins land on the dashboard, technicians/radiologists on their work queue, reception on Patients.
        if (SessionService.Can(Permission.ViewExamOrders) && SessionService.Can(Permission.ViewAuditLog))
            ShowContent(new DashboardView(_apiClient, OpenExamQueue, OpenBackup));
        else if (SessionService.Can(Permission.ViewExamOrders) && ExamsView.HasRoleQueue)
            ShowContent(new ExamsView(_apiClient));
        else if (SessionService.Can(Permission.ViewPatients))
            ShowPatients();
        else if (SessionService.Can(Permission.ViewExamOrders))
            ShowContent(new ExamsView(_apiClient));
    }

    private void ApiClient_SessionExpired() =>
        Dispatcher.Invoke(() => ForceSignOut((string)FindResource("Session.Expired")));

    private void IdleLockService_SignOutRequested() =>
        Dispatcher.Invoke(() => ForceSignOut(null));

    private void ShowContent(UserControl view)
    {
        ContentHost.Children.Clear();
        ContentHost.Children.Add(view);

        // Highlight the sidebar item for the screen now showing.
        Button? active = view switch
        {
            DashboardView => NavDashboard,
            ExamsView => NavExams,
            StatisticsView => NavStatistics,
            PatientsView => NavPatients,
            InvoicesView => NavInvoices,
            ExamTypesView => NavExamTypes,
            ReferringPhysiciansView => NavReferringPhysicians,
            UserManagementView => NavUsers,
            CustomRolesView => NavCustomRoles,
            AuditLogView => NavAuditLog,
            BackupView => NavBackup,
            ClinicSettingsView => NavClinicSettings,
            ReceiptSettingsView => NavReceiptSettings,
            _ => null,
        };
        foreach (var button in new[]
                 {
                     NavDashboard, NavExams, NavStatistics, NavPatients, NavInvoices, NavExamTypes,
                     NavReferringPhysicians, NavUsers, NavCustomRoles, NavAuditLog, NavBackup, NavClinicSettings,
                     NavReceiptSettings,
                 })
            button.Tag = button == active ? "Active" : null;
    }

    private void ShowPatients() => ShowContent(new PatientsView(_apiClient));

    private void NavDashboard_Click(object sender, RoutedEventArgs e) => ShowContent(new DashboardView(_apiClient, OpenExamQueue, OpenBackup));

    private void NavStatistics_Click(object sender, RoutedEventArgs e) => ShowContent(new StatisticsView(_apiClient));

    // Dashboard queue cards jump straight to that queue on the Exams screen.
    private void OpenExamQueue(string queue) => ShowContent(new ExamsView(_apiClient, queue));

    private void OpenBackup() => ShowContent(new BackupView(_apiClient));

    private void NavCheckIn_Click(object sender, RoutedEventArgs e)
    {
        var window = new CheckInWindow(_apiClient) { Owner = this };
        window.ShowDialog();

        // Land on the register so the new visit is visible straight away.
        if (window.CheckedIn)
        {
            if (SessionService.Can(Permission.ViewExamOrders)) ShowContent(new ExamsView(_apiClient));
            else ShowPatients();
        }
    }

    private void NavExams_Click(object sender, RoutedEventArgs e) => ShowContent(new ExamsView(_apiClient));

    private void NavPatients_Click(object sender, RoutedEventArgs e) => ShowPatients();

    private void NavInvoices_Click(object sender, RoutedEventArgs e) => ShowContent(new InvoicesView(_apiClient));

    private void NavExamTypes_Click(object sender, RoutedEventArgs e) => ShowContent(new ExamTypesView(_apiClient));

    private void NavReferringPhysicians_Click(object sender, RoutedEventArgs e) => ShowContent(new ReferringPhysiciansView(_apiClient));

    private void NavUsers_Click(object sender, RoutedEventArgs e) => ShowContent(new UserManagementView(_apiClient));

    private void NavCustomRoles_Click(object sender, RoutedEventArgs e) => ShowContent(new CustomRolesView(_apiClient));

    private void NavAuditLog_Click(object sender, RoutedEventArgs e) => ShowContent(new AuditLogView(_apiClient));

    private void NavClinicSettings_Click(object sender, RoutedEventArgs e) => ShowContent(new ClinicSettingsView(_apiClient));

    private void NavReceiptSettings_Click(object sender, RoutedEventArgs e) => ShowContent(new ReceiptSettingsView());

    private void SetupBanner_Click(object sender, RoutedEventArgs e) => ShowContent(new ClinicSettingsView(_apiClient));

    private void UpdateSetupBanner() =>
        SetupBanner.Visibility = !ClinicInfoService.IsConfigured && SessionService.Can(Permission.ManageClinicSettings)
            ? Visibility.Visible : Visibility.Collapsed;

    private void NavBackup_Click(object sender, RoutedEventArgs e) => ShowContent(new BackupView(_apiClient));

    // "Ahmad Karimi" -> "AK", "Administrator" -> "A": the letters shown in the user's avatar circle.
    private static string Initials(string? fullName)
    {
        var words = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "?";
        var first = char.ToUpperInvariant(words[0][0]).ToString();
        return words.Length == 1 ? first : first + char.ToUpperInvariant(words[^1][0]);
    }

    // The book icon opens the user guide. Someone who can manage users also looks after the installation, so they get a small
    // menu with the administrator's guide as well.
    private void Manual_Click(object sender, RoutedEventArgs e)
    {
        if (!SessionService.Can(Permission.ManageUsers))
        {
            ManualService.OpenUserGuide(this);
            return;
        }

        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = ManualButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        var userGuide = new System.Windows.Controls.MenuItem { Header = (string)FindResource("Help.UserGuide") };
        userGuide.Click += (_, _) => ManualService.OpenUserGuide(this);
        var adminGuide = new System.Windows.Controls.MenuItem { Header = (string)FindResource("Help.AdminGuide") };
        adminGuide.Click += (_, _) => ManualService.Open(this);
        menu.Items.Add(userGuide);
        menu.Items.Add(adminGuide);
        menu.IsOpen = true;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        try
        {
            await ManualUpdateCheck.RunAsync(this, (message, error) =>
            {
                if (message is null) { UpdateStatusText.Visibility = Visibility.Collapsed; return; }
                UpdateStatusText.Text = message;
                UpdateStatusText.Foreground = error
                    ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFC, 0xA5, 0xA5)) // readable on the dark sidebar
                    : (System.Windows.Media.Brush)FindResource("SidebarAccentBrush");
                UpdateStatusText.Visibility = Visibility.Visible;
            });
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void LanguageToggle_Click(object sender, RoutedEventArgs e)
    {
        UpdateStatusText.Visibility = Visibility.Collapsed; // the message would still be in the old language
        LanguageService.Toggle();
        var settings = ClientSettings.Load();
        settings.Language = Helpers.AppSession.Language.ToString();
        settings.Save();
    }

    private void CalendarToggle_Click(object sender, RoutedEventArgs e)
    {
        Helpers.AppSession.CalendarType = Helpers.AppSession.CalendarType == Helpers.CalendarType.Shamsi
            ? Helpers.CalendarType.Gregorian
            : Helpers.CalendarType.Shamsi;

        var settings = ClientSettings.Load();
        settings.CalendarType = Helpers.AppSession.CalendarType.ToString();
        settings.Save();
    }

    private void ChangePassword_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ChangePasswordDialog(_apiClient) { Owner = this };
        dialog.ShowDialog();
    }

    private void SignOut_Click(object sender, RoutedEventArgs e) => ForceSignOut(null);

    private void ForceSignOut(string? message)
    {
        _apiClient.SessionExpired -= ApiClient_SessionExpired;
        IdleLockService.SignOutRequested -= IdleLockService_SignOutRequested;
        IdleLockService.Stop();
        SessionService.End();
        _apiClient.ClearSession();

        var login = new LoginWindow();
        Application.Current.MainWindow = login;
        login.Show();
        Close();

        if (message is not null)
            MessageBox.Show(login, message, (string)login.FindResource("App.Title"), MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
