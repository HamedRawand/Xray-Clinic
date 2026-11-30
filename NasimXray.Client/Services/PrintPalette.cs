using System.Windows.Media;

namespace NasimXray.Client.Services;

// The colours of the printed pages, taken from the clinic's logo: deep navy for the clinic name in the header, teal for lines and
// field backgrounds. Body text stays black. One place, so the report page, the PDF, the invoice and the physician card
// always match.
public static class PrintPalette
{
    // Hex values (for the PDF writer).
    public const string NavyHex = "#13297F";
    public const string TealHex = "#12A0A8";
    public const string TealSoftHex = "#8FCBCE";
    public const string TealTintHex = "#E3F4F5";

    public static readonly Brush Navy = Make(0x13, 0x29, 0x7F);
    public static readonly Brush Teal = Make(0x12, 0xA0, 0xA8);
    public static readonly Brush TealSoft = Make(0x8F, 0xCB, 0xCE);   // thin grid lines
    public static readonly Brush TealTint = Make(0xE3, 0xF4, 0xF5);   // label / header backgrounds

    private static Brush Make(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
