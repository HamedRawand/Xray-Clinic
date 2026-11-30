using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NasimXray.Client.Helpers;
using NasimXray.Shared.Dtos.ReferringPhysicians;

namespace NasimXray.Client.Services;

// Prints one referring physician's details (name, clinic, phone, address) on a normal printer (sized for A5 or A6), as a card under the
// clinic's own heading, so the reception can hand it to a patient who is sent to that doctor.
public static class PhysicianPrinter
{
    private const double CardWidth = 440;      // the card is designed at this width (device-independent pixels)

    // The card as it is printed: clinic heading, the physician's details, and the print date.
    public static FrameworkElement BuildCard(ReferringPhysicianDto physician)
    {
        var isDari = AppSession.Language == AppLanguage.Dari;
        var profile = ClinicInfoService.Profile;
        var dark = Brushes.Black;
        var muted = new SolidColorBrush(Color.FromRgb(80, 80, 80));

        var stack = new StackPanel();

        // ---- the clinic's heading (logo, name in the active language and the other one underneath, contact line).
        // When the logo already shows the clinic's name it is drawn larger and the name is not typed again.
        var logoHasName = ClinicInfoService.LogoReplacesName;
        if (ClinicInfoService.Logo is { } logo)
            stack.Children.Add(logoHasName
                ? new Image { Source = logo, MaxHeight = 100, MaxWidth = 340, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) }
                : new Image { Source = logo, MaxHeight = 56, MaxWidth = 160, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) });

        var english = profile?.NameEnglish;
        var dari = profile?.NameDari;
        if (string.IsNullOrWhiteSpace(english) && string.IsNullOrWhiteSpace(dari)) english = ClinicInfoService.Title;
        var first = isDari ? dari : english;
        var second = isDari ? english : dari;
        if (string.IsNullOrWhiteSpace(first)) { first = second; second = null; }

        if (!logoHasName)
        {
            stack.Children.Add(Text(first!, 18, bold: true, PrintPalette.Navy, center: true));
            if (!string.IsNullOrWhiteSpace(second)) stack.Children.Add(Text(second!, 13, bold: true, PrintPalette.Navy, center: true));
        }
        if (!string.IsNullOrWhiteSpace(profile?.Tagline)) stack.Children.Add(Text(profile!.Tagline!, 11, bold: false, muted, center: true));
        var contact = string.Join("   ", new[] { profile?.Address, profile?.Phone, profile?.Email }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (contact.Length > 0) stack.Children.Add(Text(contact, 11, bold: false, muted, center: true, ltr: true));

        stack.Children.Add(Rule(14));

        // ---- the physician
        stack.Children.Add(Text(Res("RefPhysicians.PrintTitle"), 11, bold: false, muted, center: true));
        stack.Children.Add(Text(physician.Name, 22, bold: true, dark, center: true, margin: new Thickness(0, 2, 0, 14)));

        AddRow(stack, Res("RefPhysicians.Clinic"), physician.ClinicName, muted, dark, ltr: false);
        AddRow(stack, Res("RefPhysicians.Phone"), physician.PhoneNumber, muted, dark, ltr: true);
        AddRow(stack, Res("RefPhysicians.Address"), physician.Address, muted, dark, ltr: false);

        stack.Children.Add(Rule(10));
        stack.Children.Add(Text($"{Res("RefPhysicians.PrintedOn")}: {CalendarFormat.Format(DateTime.Now, "date")}", 10, bold: false, muted, center: true));

        return new Border
        {
            Width = CardWidth,
            Padding = new Thickness(28, 24, 28, 20),
            Background = Brushes.White,
            FlowDirection = isDari ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Child = stack,
        };
    }

    // The small menu under the Print button: normal printer (A5 or A6 paper) or the thermal receipt printer.
    public static void ShowPrintMenu(FrameworkElement anchor, Window? owner, ReferringPhysicianDto physician) =>
        PaperPrinter.ShowMenu(anchor, owner, physician.Name, () => BuildCard(physician), CardWidth,
            () => Receipt.ReceiptPrintService.PrintPhysician(owner, physician));

    // ---- pieces ---------------------------------------------------------------------------------------------------

    private static string Res(string key) => (string)Application.Current.FindResource(key);

    private static TextBlock Text(string text, double size, bool bold, Brush brush, bool center = false, bool ltr = false, Thickness? margin = null)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = brush,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
            Margin = margin ?? new Thickness(0, 1, 0, 1),
        };
        // Numbers, phone numbers and e-mail addresses always read left to right, but still start at the card's own edge.
        if (ltr)
        {
            block.FlowDirection = FlowDirection.LeftToRight;
            if (!center && AppSession.Language == AppLanguage.Dari) block.TextAlignment = TextAlignment.Right;
        }
        return block;
    }

    private static Border Rule(double space) => new()
    {
        Height = 1.5, Background = PrintPalette.Teal, Margin = new Thickness(0, space, 0, space),
    };

    // A label with its value underneath; a field that is empty is left out.
    private static void AddRow(StackPanel stack, string label, string? value, Brush muted, Brush dark, bool ltr)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        stack.Children.Add(Text(label, 10.5, bold: false, muted, margin: new Thickness(0, 6, 0, 0)));
        stack.Children.Add(Text(value.Trim(), 14, bold: false, dark, ltr: ltr, margin: new Thickness(0, 0, 0, 2)));
    }
}
