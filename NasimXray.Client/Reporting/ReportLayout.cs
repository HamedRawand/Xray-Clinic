using System.Text.Json;
using System.Text.Json.Serialization;

namespace NasimXray.Client.Reporting;

// Page settings of one report: A4, portrait or landscape, with one margin on all four sides (kept at 15 mm or more
// because the running header and the page-number footer are printed inside the top and bottom margin).
// What is stored with the report is only Landscape and MarginMm. On a PC set up for pre-printed letterhead paper,
// WithPaper() gives the layout actually used there: portrait, with that paper's own margin on each side.
public sealed class ReportLayout
{
    public const double MinMarginMm = 15;
    public const double MaxMarginMm = 40;
    public const double DefaultMarginMm = 20;

    private const double A4ShortMm = 210;
    private const double A4LongMm = 297;

    public bool Landscape { get; set; }
    public double MarginMm { get; set; } = DefaultMarginMm;

    // Not stored: set only by WithPaper().
    [JsonIgnore] public ReportPaperSettings? Paper { get; private set; }

    public static double MmToDip(double mm) => mm / 25.4 * 96.0;
    public static double DipToMm(double dip) => dip / 96.0 * 25.4;

    [JsonIgnore] public bool PrePrinted => Paper is not null;

    // Pre-printed letterhead paper is portrait, so the stored orientation is ignored there.
    [JsonIgnore] public bool IsLandscape => !PrePrinted && Landscape;

    // Sizes in device-independent units (1/96 inch), the unit WPF lays out and prints in.
    [JsonIgnore] public double PageWidth => MmToDip(IsLandscape ? A4LongMm : A4ShortMm);
    [JsonIgnore] public double PageHeight => MmToDip(IsLandscape ? A4ShortMm : A4LongMm);
    [JsonIgnore] public double MarginLeft => MmToDip(Paper?.LeftMm ?? MarginMm);
    [JsonIgnore] public double MarginRight => MmToDip(Paper?.RightMm ?? MarginMm);
    [JsonIgnore] public double MarginTop => MmToDip(Paper?.TopMm ?? MarginMm);
    [JsonIgnore] public double MarginBottom => MmToDip(Paper?.BottomMm ?? MarginMm);
    [JsonIgnore] public double ContentWidth => PageWidth - MarginLeft - MarginRight;
    [JsonIgnore] public double ContentHeight => PageHeight - MarginTop - MarginBottom;

    public ReportLayout Clone() => new() { Landscape = Landscape, MarginMm = MarginMm, Paper = Paper };

    // The layout to use on a PC with these paper settings (unchanged when they say "our own page").
    public ReportLayout WithPaper(ReportPaperSettings? paper)
    {
        var copy = Clone();
        copy.Paper = paper is { PrePrinted: true } ? paper.Clone().Normalize() : null;
        return copy;
    }

    public ReportLayout Normalized()
    {
        MarginMm = double.IsFinite(MarginMm) ? Math.Clamp(MarginMm, MinMarginMm, MaxMarginMm) : DefaultMarginMm;
        return this;
    }

    public string ToJson() => JsonSerializer.Serialize(Normalized());

    public static ReportLayout FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new ReportLayout();
        try
        {
            return (JsonSerializer.Deserialize<ReportLayout>(json) ?? new ReportLayout()).Normalized();
        }
        catch (JsonException)
        {
            return new ReportLayout();
        }
    }
}
