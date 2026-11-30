using System.Windows;
using NasimXray.Client.Services;
using NasimXray.Shared.Dtos.ReferringPhysicians;

namespace NasimXray.Client.Views;

public partial class ReferringPhysicianEditDialog : Window
{
    private readonly ApiClient _apiClient;
    private readonly int? _id;

    public ReferringPhysicianEditDialog(ApiClient apiClient, ReferringPhysicianDto? existing = null)
    {
        InitializeComponent();
        _apiClient = apiClient;
        _id = existing?.Id;

        if (existing is not null)
        {
            NameBox.Text = existing.Name;
            ClinicBox.Text = existing.ClinicName;
            PhoneBox.Text = existing.PhoneNumber;
            AddressBox.Text = existing.Address;
            ActiveBox.IsChecked = existing.IsActive;
        }
    }

    // What is typed in the form (saved or not).
    private ReferringPhysicianUpsertRequest FormValues() => new()
    {
        Name = NameBox.Text.Trim(),
        ClinicName = string.IsNullOrWhiteSpace(ClinicBox.Text) ? null : ClinicBox.Text.Trim(),
        PhoneNumber = string.IsNullOrWhiteSpace(PhoneBox.Text) ? null : PhoneBox.Text.Trim(),
        Address = string.IsNullOrWhiteSpace(AddressBox.Text) ? null : AddressBox.Text.Trim(),
        IsActive = ActiveBox.IsChecked == true,
    };

    // Prints the details as they are in the form, so they can be checked before saving.
    private void Print_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ShowError((string)FindResource("RefPhysicians.NameRequired"));
            return;
        }

        var values = FormValues();
        PhysicianPrinter.ShowPrintMenu(PrintButton, this, new ReferringPhysicianDto
        {
            Id = _id ?? 0, Name = values.Name, ClinicName = values.ClinicName, PhoneNumber = values.PhoneNumber,
            Address = values.Address, IsActive = values.IsActive,
        });
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ShowError((string)FindResource("RefPhysicians.NameRequired"));
            return;
        }

        var request = FormValues();

        try
        {
            if (_id.HasValue)
                await _apiClient.UpdateReferringPhysicianAsync(_id.Value, request);
            else
                await _apiClient.CreateReferringPhysicianAsync(request);

            DialogResult = true;
            Close();
        }
        catch (ApiException ex)
        {
            ShowError((string)FindResource($"Api.{ex.Reason}"));
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
