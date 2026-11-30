namespace NasimXray.Client.Services.Receipt;

// How receipts are printed on THIS PC. Stored in client_settings.json: the printer, paper roll and driver
// differ from one PC to the next, so (unlike the clinic's name and logo) these are not shared through the server.
public class ReceiptPrintSettings
{
    public const int DefaultCopies = 1;

    public string? PrinterName { get; set; }

    // Width of the paper roll: 58 or 80 mm.
    public int PaperWidthMm { get; set; } = 80;

    // Points; the receipt's headings and totals are scaled from this.
    public double FontSize { get; set; } = 9;

    // 1.0 = tight, 1.5 = airy.
    public double LineSpacing { get; set; } = 1.15;

    public double MarginMm { get; set; } = 2;

    // "Left" | "Center" | "Right" (physical sides, in both languages).
    public string HeaderAlignment { get; set; } = "Center";
    public string FooterAlignment { get; set; } = "Center";

    public int Copies { get; set; } = DefaultCopies;

    // Sends the ESC/POS cut command after each copy (for printers whose driver does not cut by itself).
    public bool AutoCut { get; set; }

    public bool ShowLogo { get; set; } = true;

    // Empty = the standard thank-you line in the active language.
    public string? FooterMessage { get; set; }

    public ReceiptPrintSettings Clone() => (ReceiptPrintSettings)MemberwiseClone();

    // Keeps hand-edited or old files inside what the layout can handle.
    public void Normalize()
    {
        if (PaperWidthMm != 58) PaperWidthMm = 80;
        FontSize = Math.Clamp(FontSize, 6, 16);
        LineSpacing = Math.Clamp(LineSpacing, 1.0, 2.0);
        MarginMm = Math.Clamp(MarginMm, 0, 6);
        Copies = Math.Clamp(Copies, 1, 9);
        HeaderAlignment = NormalizeAlignment(HeaderAlignment);
        FooterAlignment = NormalizeAlignment(FooterAlignment);
    }

    private static string NormalizeAlignment(string? value) =>
        value is "Left" or "Right" ? value : "Center";
}
