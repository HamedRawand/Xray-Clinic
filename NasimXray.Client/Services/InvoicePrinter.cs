using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NasimXray.Client.Helpers;
using NasimXray.Client.Services.Receipt;
using NasimXray.Shared.Dtos.Billing;

namespace NasimXray.Client.Services;

// The Print buttons for an invoice: a small menu - normal printer (A5 or A6 paper, no border) or the thermal receipt printer
// (this PC's Receipt Printing setup). The paper versions use the same content as the receipt (clinic heading, items, totals,
// payments, footer message) with the same wording settings, laid out on a wider page.
public static class InvoicePrinter
{
    private const double DesignWidth = 440;   // the page content is designed at this width, then scaled to the sheet
    private const double SidePadding = 28;

    public static void ShowPrintMenu(FrameworkElement anchor, Window? owner, InvoiceDto invoice) =>
        PaperPrinter.ShowMenu(anchor, owner, $"Invoice {invoice.Id}", () => BuildPage(invoice), DesignWidth,
            () => ReceiptPrintService.PrintReceipt(owner, invoice));

    // The invoice as it is printed on paper: the receipt blocks in a plain white column, no frame, with the logo in colour.
    public static FrameworkElement BuildPage(InvoiceDto invoice)
    {
        var settings = ClientSettings.Load().Receipt.Clone();
        settings.Normalize();
        var isDari = AppSession.Language == AppLanguage.Dari;

        var panel = new StackPanel();
        foreach (var block in ReceiptBuilder.Build(invoice, settings, DesignWidth - 2 * SidePadding, isDari, colorLogo: true))
            panel.Children.Add(block);

        return new Border
        {
            Width = DesignWidth,
            Padding = new Thickness(SidePadding, 0, SidePadding, 0),
            Background = Brushes.White,
            Child = panel,
        };
    }
}
