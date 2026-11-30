using System.IO;
using System.Windows.Media.Imaging;
using NasimXray.Client.Services;
using Serilog;

namespace NasimXray.Client.Reporting;

// How reports are printed on THIS PC: on our own designed page (letterhead, footer and page number printed by the
// program), or onto the clinic's pre-printed letterhead paper, where the program prints only the patient block and the
// report text inside the clear area between the paper's header and footer artwork. Kept per PC (client_settings.json)
// because it depends on the paper in that PC's printer, not on the report.
public sealed class ReportPaperSettings
{
    // Measured on the clinic's current letterhead: header artwork to about 57 mm from the top, signature and footer
    // artwork from about 63 mm above the bottom edge. Each clinic adjusts these for its own paper.
    public const double DefaultTopMm = 58;
    public const double DefaultBottomMm = 65;
    public const double DefaultSideMm = 15;

    public bool PrePrinted { get; set; }
    public double TopMm { get; set; } = DefaultTopMm;
    public double BottomMm { get; set; } = DefaultBottomMm;
    public double LeftMm { get; set; } = DefaultSideMm;
    public double RightMm { get; set; } = DefaultSideMm;

    // A copy of the letterhead picture kept in the program's folder. Shown behind the text on screen and in the preview
    // so the radiologist sees where the words will land; never sent to the printer.
    public string? LetterheadImagePath { get; set; }

    public ReportPaperSettings Clone() => (ReportPaperSettings)MemberwiseClone();

    public ReportPaperSettings Normalize()
    {
        TopMm = Clamp(TopMm, 15, 120, DefaultTopMm);
        BottomMm = Clamp(BottomMm, 15, 120, DefaultBottomMm);
        LeftMm = Clamp(LeftMm, 5, 50, DefaultSideMm);
        RightMm = Clamp(RightMm, 5, 50, DefaultSideMm);
        // Whatever is chosen, a usable body must remain on an A4 page (297 mm).
        if (TopMm + BottomMm > 297 - 80)
        {
            TopMm = DefaultTopMm;
            BottomMm = DefaultBottomMm;
        }
        return this;
    }

    private static double Clamp(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

    // ---- storage --------------------------------------------------------------------------------------------------

    public static ReportPaperSettings Load() => ClientSettings.Load().ReportPaper.Normalize();

    public void Save()
    {
        var settings = ClientSettings.Load();
        settings.ReportPaper = Clone().Normalize();
        settings.Save();
    }

    private static string LetterheadFolder => NasimXray.Shared.AppFolders.Resolve(Environment.SpecialFolder.LocalApplicationData);

    // Reads a picture the user chose (PNG, JPEG, BMP, or WebP where Windows can decode it), stores it as a PNG in the
    // program's folder and returns the stored path; null when the file is not a picture Windows can read.
    public static string? ImportLetterhead(string sourcePath)
    {
        try
        {
            BitmapDecoder decoder;
            using (var input = File.OpenRead(sourcePath))
                decoder = BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0) return null;

            Directory.CreateDirectory(LetterheadFolder);
            var target = Path.Combine(LetterheadFolder, "report_letterhead.png");
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(decoder.Frames[0]));
            using (var output = File.Create(target))
                encoder.Save(output);
            return target;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "The letterhead picture could not be read");
            return null;
        }
    }

    public BitmapSource? LoadLetterhead()
    {
        if (string.IsNullOrWhiteSpace(LetterheadImagePath) || !File.Exists(LetterheadImagePath)) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(LetterheadImagePath, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "The stored letterhead picture could not be loaded");
            return null;
        }
    }
}
