using System.Windows;
using NasimXray.Shared.Dtos.Billing;

namespace NasimXray.Client.Services.Receipt;

// What the Print receipt buttons and the Test print button call: prints with this PC's saved settings and
// turns failures into messages in the active language.
public static class ReceiptPrintService
{
    public static void PrintReceipt(Window? owner, InvoiceDto invoice) =>
        Run(owner, settings => ReceiptPrinter.PrintReceipt(invoice, settings), isTest: false);

    // A referring physician's details on this PC's receipt printer (same setup as the receipts).
    public static void PrintPhysician(Window? owner, NasimXray.Shared.Dtos.ReferringPhysicians.ReferringPhysicianDto physician) =>
        Run(owner, settings => ReceiptPrinter.PrintPhysician(physician, settings), isTest: false);

    public static void PrintTest(Window? owner, ReceiptPrintSettings settings) =>
        Run(owner, _ => ReceiptPrinter.PrintTest(settings), isTest: true, settings);

    private static void Run(Window? owner, Func<ReceiptPrintSettings, ReceiptPrintResult> print, bool isTest, ReceiptPrintSettings? settings = null)
    {
        settings ??= ClientSettings.Load().Receipt;
        try
        {
            var result = print(settings);
            if (result.CutCommandFailed)
                Show(owner, "Receipt.CutFailed", MessageBoxImage.Warning);
            // Only the test print explains this: once set up, a daily receipt should not nag at every sale.
            if (isTest && result.PaperWidthIgnored)
                Show(owner, "Receipt.PaperIgnored", MessageBoxImage.Warning);
        }
        catch (ReceiptPrintException ex)
        {
            Show(owner, ex.Reason switch
            {
                ReceiptPrintFailure.NoPrinter => "Receipt.NoPrinter",
                ReceiptPrintFailure.PrinterMissing => "Receipt.PrinterMissing",
                _ => "Receipt.PrintFailed",
            }, MessageBoxImage.Warning, ex.Reason == ReceiptPrintFailure.PrintFailed ? ex.Message : null);
        }
    }

    private static void Show(Window? owner, string key, MessageBoxImage icon, string? detail = null)
    {
        var app = Application.Current;
        var text = (string)app.FindResource(key);
        if (!string.IsNullOrWhiteSpace(detail)) text += "\n\n" + detail;
        var title = (string)app.FindResource("App.Title");
        if (owner is not null) MessageBox.Show(owner, text, title, MessageBoxButton.OK, icon);
        else MessageBox.Show(text, title, MessageBoxButton.OK, icon);
    }
}
