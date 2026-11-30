using NasimXray.Shared.Enums;

namespace NasimXray.Shared.Dtos.Reports;

public class MeasurementValueDto
{
    public int FieldDefinitionId { get; set; }
    public string FieldKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public MeasurementDataType DataType { get; set; }
    public string? Value { get; set; }
}

public class ReportAmendmentDto
{
    public int Id { get; set; }
    public string? PreviousFindings { get; set; }
    public string? PreviousImpression { get; set; }
    // The formatted body (FlowDocument XAML) as it was before the amendment; null for amendments made before the editor existed.
    public string? PreviousContentXaml { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string AmendedByName { get; set; } = string.Empty;
    public DateTime AmendedAt { get; set; }
}

public class ReportDto
{
    public int Id { get; set; }
    public int ExamOrderId { get; set; }
    public string? Findings { get; set; }
    public string? Impression { get; set; }
    // The formatted report body (sanitised FlowDocument XAML) and its page settings (JSON); null for reports written as plain text.
    public string? ContentXaml { get; set; }
    public string? LayoutJson { get; set; }
    public int ReportedById { get; set; }
    public string ReportedByName { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public string? FinalizedByName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public uint RowVersion { get; set; }
    public List<MeasurementValueDto> Measurements { get; set; } = [];
    public List<ReportAmendmentDto> Amendments { get; set; } = [];
}

public class MeasurementValueRequest
{
    public int FieldDefinitionId { get; set; }
    public string? Value { get; set; }
}

public class ReportSaveRequest
{
    public string? Findings { get; set; }
    public string? Impression { get; set; }
    public string? ContentXaml { get; set; }
    public string? LayoutJson { get; set; }
    public List<MeasurementValueRequest> Measurements { get; set; } = [];
    public uint? RowVersion { get; set; }
    // Background auto-save: stored like a normal save but not written to the audit log each time.
    public bool AutoSave { get; set; }
}

public class ReportFinalizeRequest
{
    public uint RowVersion { get; set; }
}

public class ReportAmendRequest
{
    public string? Findings { get; set; }
    public string? Impression { get; set; }
    public string? ContentXaml { get; set; }
    public string? LayoutJson { get; set; }
    public List<MeasurementValueRequest> Measurements { get; set; } = [];
    public string Reason { get; set; } = string.Empty;
    public uint RowVersion { get; set; }
}

// A reusable report layout (the body only; the letterhead and patient block are generated for every report).
public class ReportTemplateDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ContentXaml { get; set; } = string.Empty;
    public string? LayoutJson { get; set; }
    // Shared templates are visible to every radiologist; otherwise only the owner sees it.
    public bool IsShared { get; set; }
    // Set when this customizes one of the program's built-in templates (its key, e.g. "radiology"); IsHidden then says
    // whether that built-in is left out of the menu. ContentXaml is empty when a built-in was only hidden.
    public string? BuiltInKey { get; set; }
    public bool IsHidden { get; set; }
    public int OwnerId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    // True when the signed-in user owns the template (and so may rename, change or delete it).
    public bool IsMine { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class ReportTemplateSaveRequest
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ContentXaml { get; set; } = string.Empty;
    public string? LayoutJson { get; set; }
    public bool IsShared { get; set; }
}