using System.Windows;
using NasimXray.Client.Services;
using NasimXray.Shared;
using NasimXray.Shared.Dtos.Billing;
using NasimXray.Shared.Enums;

namespace NasimXray.Client.Views;

// Voids an invoice: asks for the (required) reason, how to refund what was paid, and whether to cancel the exams too,
// then calls the API. The voided invoice comes back in Result.
public partial class VoidInvoiceDialog : Window
{
    private readonly ApiClient _apiClient;
    private readonly InvoiceDto _invoice;

    public InvoiceDto? Result { get; private set; }

    public VoidInvoiceDialog(ApiClient apiClient, InvoiceDto invoice)
    {
        InitializeComponent();
        _apiClient = apiClient;
        _invoice = invoice;

        HeaderText.Text = $"{(string)FindResource("InvoiceDetail.TitlePrefix")}{invoice.Id}";
        SummaryText.Text = $"{invoice.PatientName} — {(string)FindResource("Invoices.Total")}: {Currency.Format(invoice.Total)} — {(string)FindResource("Invoices.Paid")}: {Currency.Format(invoice.AmountPaid)}";

        // The refund choice only matters when money was received.
        RefundPanel.Visibility = invoice.AmountPaid > 0 ? Visibility.Visible : Visibility.Collapsed;
        RefundText.Text = string.Format((string)FindResource("VoidInvoice.RefundFormat"), Currency.Format(invoice.AmountPaid));
        var options = new List<Helpers.ComboOption> { new((string)FindResource("VoidInvoice.RefundSame"), "same") };
        options.AddRange(Enum.GetValues<PaymentMethod>().Select(m => new Helpers.ComboOption((string)FindResource($"PaymentMethod.{m}"), m)));
        RefundMethodBox.ItemsSource = options;
        RefundMethodBox.DisplayMemberPath = "Label";
        RefundMethodBox.SelectedValuePath = "Value";
        RefundMethodBox.SelectedIndex = 0;

        Loaded += (_, _) => ReasonBox.Focus();
    }

    private async void Submit_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        var reason = ReasonBox.Text.Trim();
        if (reason.Length == 0)
        {
            ErrorText.Text = (string)FindResource("VoidInvoice.ReasonRequired");
            ErrorText.Visibility = Visibility.Visible;
            return;
        }

        SubmitButton.IsEnabled = false;
        try
        {
            Result = await _apiClient.VoidInvoiceAsync(_invoice.Id, new InvoiceVoidRequest
            {
                Reason = reason,
                RowVersion = _invoice.RowVersion,
                RefundMethod = RefundMethodBox.SelectedValue is PaymentMethod method ? method : null,
                CancelExams = CancelExamsBox.IsChecked == true,
            });
            DialogResult = true;
            Close();
        }
        catch (ApiException ex)
        {
            SubmitButton.IsEnabled = true;
            DialogHelper.ShowApiError(this, ex);
        }
    }
}
