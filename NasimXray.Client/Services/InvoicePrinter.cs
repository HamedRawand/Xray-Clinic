using System.Windows;
using NasimXray.Client.Services.Receipt;
using NasimXray.Shared.Dtos.Billing;

namespace NasimXray.Client.Services;

// The Print buttons for an invoice: a small menu - normal printer (A5 or A6 paper, the invoice page laid out by InvoicePage,
// no border) or the thermal receipt printer (this PC's Receipt Printing setup).
public static class InvoicePrinter
{
    public static void ShowPrintMenu(FrameworkElement anchor, Window? owner, InvoiceDto invoice) =>
        PaperPrinter.ShowMenu(anchor, owner, $"Invoice {invoice.Id}", () => InvoicePage.Build(invoice), InvoicePage.DesignWidth,
            () => ReceiptPrintService.PrintReceipt(owner, invoice));
}
