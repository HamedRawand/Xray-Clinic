namespace NasimXray.Api.Models;

// A radiologist's own reusable report layout (body only: the letterhead and patient block are generated per report).
// The clinic's built-in templates live in the client; only user-made ones are stored here.
public class ReportTemplate
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Sanitised FlowDocument XAML (see ReportDocumentGuard) and page settings as JSON.
    public string ContentXaml { get; set; } = string.Empty;
    public string? LayoutJson { get; set; }

    // Visible to every radiologist when true; otherwise only to the owner.
    public bool IsShared { get; set; }

    // Set when this row customizes (or hides) one of the program's built-in templates, e.g. "radiology". There is at most
    // one such row per built-in; it is shared with everyone, so the whole clinic uses the customized version.
    public string? BuiltInKey { get; set; }

    // A hidden built-in is left out of the Templates menu. Its row may carry a customized body or none (empty).
    public bool IsHidden { get; set; }

    public int OwnerId { get; set; }
    public User Owner { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
