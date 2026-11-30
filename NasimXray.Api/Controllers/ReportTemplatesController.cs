using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NasimXray.Api.Data;
using NasimXray.Api.Models;
using NasimXray.Api.Services;
using NasimXray.Shared.Dtos.Reports;
using NasimXray.Shared.Enums;
using NasimXray.Shared.Reports;

namespace NasimXray.Api.Controllers;

// A radiologist's own report layouts. Anyone who may read reports sees their own and the shared ones; only the owner
// changes or deletes a template. (The clinic's built-in templates are part of the client and are not stored here.)
[ApiController]
[Route("api/report-templates")]
[Authorize]
public class ReportTemplatesController(AppDbContext db, AuditService audit) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = nameof(Permission.ViewReports))]
    public async Task<ActionResult<List<ReportTemplateDto>>> List()
    {
        var me = User.GetUserId();
        var templates = await db.ReportTemplates.AsNoTracking()
            .Include(t => t.Owner)
            .Where(t => t.IsShared || t.OwnerId == me)
            .OrderBy(t => t.Name)
            .ToListAsync();
        return templates.Select(t => ToDto(t, me)).ToList();
    }

    [HttpPost]
    [Authorize(Policy = nameof(Permission.CreateReport))]
    public async Task<ActionResult<ReportTemplateDto>> Create(ReportTemplateSaveRequest request)
    {
        if (Validate(request) is { } problem) return BadRequest(new { message = problem });

        var me = User.GetUserId();
        var template = new ReportTemplate
        {
            Name = request.Name.Trim(),
            Description = Clean(request.Description),
            ContentXaml = request.ContentXaml,
            LayoutJson = request.LayoutJson,
            IsShared = request.IsShared,
            OwnerId = me,
        };
        db.ReportTemplates.Add(template);
        await db.SaveChangesAsync();
        await audit.LogAsync(me, "ReportTemplateCreated", nameof(ReportTemplate), template.Id.ToString(), template.Name);

        await db.Entry(template).Reference(t => t.Owner).LoadAsync();
        return ToDto(template, me);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = nameof(Permission.CreateReport))]
    public async Task<ActionResult<ReportTemplateDto>> Update(int id, ReportTemplateSaveRequest request)
    {
        var me = User.GetUserId();
        var template = await db.ReportTemplates.Include(t => t.Owner).FirstOrDefaultAsync(t => t.Id == id);
        if (template is null) return NotFound();
        if (template.BuiltInKey is not null) return BadRequest(new { message = "This is a customized built-in template: change it from Customize built-in templates." });
        if (template.OwnerId != me) return Forbid();
        if (Validate(request) is { } problem) return BadRequest(new { message = problem });

        template.Name = request.Name.Trim();
        template.Description = Clean(request.Description);
        template.ContentXaml = request.ContentXaml;
        template.LayoutJson = request.LayoutJson;
        template.IsShared = request.IsShared;
        template.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await audit.LogAsync(me, "ReportTemplateUpdated", nameof(ReportTemplate), template.Id.ToString(), template.Name);
        return ToDto(template, me);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = nameof(Permission.CreateReport))]
    public async Task<IActionResult> Delete(int id)
    {
        var me = User.GetUserId();
        var template = await db.ReportTemplates.FirstOrDefaultAsync(t => t.Id == id);
        if (template is null) return NotFound();
        if (template.BuiltInKey is not null) return BadRequest(new { message = "This is a customized built-in template: use Restore original instead." });
        if (template.OwnerId != me) return Forbid();

        db.ReportTemplates.Remove(template);
        await db.SaveChangesAsync();
        await audit.LogAsync(me, "ReportTemplateDeleted", nameof(ReportTemplate), id.ToString(), template.Name);
        return NoContent();
    }

    // ---- customizing the program's built-in templates ------------------------------------------------------------------
    // The built-in templates (Radiology, X-ray, ...) are part of the client. A radiologist can replace the text of one with
    // their own version, which is then used by every PC; Restore original removes the replacement, and a built-in can be
    // hidden from the menu. Any radiologist may do this (it needs the permission to write reports).

    [HttpPut("built-in/{key}")]
    [Authorize(Policy = nameof(Permission.CreateReport))]
    public async Task<ActionResult<ReportTemplateDto>> CustomizeBuiltIn(string key, ReportTemplateSaveRequest request)
    {
        if (!ValidKey(key)) return BadRequest(new { message = "Unknown built-in template." });
        if (Validate(request) is { } problem) return BadRequest(new { message = problem });

        var me = User.GetUserId();
        var row = await db.ReportTemplates.Include(t => t.Owner).FirstOrDefaultAsync(t => t.BuiltInKey == key);
        if (row is null)
        {
            row = new ReportTemplate { BuiltInKey = key, IsShared = true };
            db.ReportTemplates.Add(row);
        }

        row.Name = request.Name.Trim();
        row.Description = Clean(request.Description);
        row.ContentXaml = request.ContentXaml;
        row.LayoutJson = request.LayoutJson;
        row.IsHidden = false;
        row.IsShared = true;
        row.OwnerId = me; // the last person to customize it
        row.UpdatedAt = DateTime.UtcNow;

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Someone else customized this template at the same moment. Try again." });
        }

        await audit.LogAsync(me, "ReportTemplateCustomized", nameof(ReportTemplate), row.Id.ToString(), key);
        await db.Entry(row).Reference(t => t.Owner).LoadAsync();
        return ToDto(row, me);
    }

    [HttpDelete("built-in/{key}")]
    [Authorize(Policy = nameof(Permission.CreateReport))]
    public async Task<IActionResult> RestoreBuiltIn(string key)
    {
        if (!ValidKey(key)) return BadRequest(new { message = "Unknown built-in template." });

        var row = await db.ReportTemplates.FirstOrDefaultAsync(t => t.BuiltInKey == key);
        if (row is null) return NoContent(); // already original

        db.ReportTemplates.Remove(row);
        await db.SaveChangesAsync();
        await audit.LogAsync(User.GetUserId(), "ReportTemplateRestored", nameof(ReportTemplate), key, key);
        return NoContent();
    }

    [HttpPut("built-in/{key}/hidden")]
    [Authorize(Policy = nameof(Permission.CreateReport))]
    public async Task<IActionResult> SetBuiltInHidden(string key, [FromQuery] bool hidden)
    {
        if (!ValidKey(key)) return BadRequest(new { message = "Unknown built-in template." });

        var me = User.GetUserId();
        var row = await db.ReportTemplates.FirstOrDefaultAsync(t => t.BuiltInKey == key);
        if (row is null)
        {
            if (!hidden) return NoContent();
            row = new ReportTemplate { BuiltInKey = key, Name = key, ContentXaml = string.Empty, IsShared = true, OwnerId = me };
            db.ReportTemplates.Add(row);
        }

        row.IsHidden = hidden;
        row.UpdatedAt = DateTime.UtcNow;

        // A row that no longer hides anything and carries no customized text has no reason to exist.
        if (!hidden && string.IsNullOrEmpty(row.ContentXaml)) db.ReportTemplates.Remove(row);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "Someone else changed this template at the same moment. Try again." });
        }

        await audit.LogAsync(me, hidden ? "ReportTemplateHidden" : "ReportTemplateShown", nameof(ReportTemplate), key, key);
        return NoContent();
    }

    // Keys are short lowercase words chosen by the client ("radiology", "xray", ...).
    private static bool ValidKey(string key) =>
        key.Length is >= 1 and <= 40 && key.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
    private static string? Validate(ReportTemplateSaveRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return "Enter a name for the template.";
        if (request.Name.Trim().Length > 150) return "The template name is too long.";
        if (string.IsNullOrWhiteSpace(request.ContentXaml)) return "The template is empty.";
        if (!ReportDocumentGuard.IsSafe(request.ContentXaml, out var error)) return error;
        if (request.LayoutJson is { Length: > 500 }) return "The page settings are invalid.";
        return null;
    }

    private static string? Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : (text.Trim().Length > 300 ? text.Trim()[..300] : text.Trim());

    private static ReportTemplateDto ToDto(ReportTemplate t, int me) => new()
    {
        Id = t.Id,
        Name = t.Name,
        Description = t.Description,
        ContentXaml = t.ContentXaml,
        LayoutJson = t.LayoutJson,
        IsShared = t.IsShared,
        BuiltInKey = t.BuiltInKey,
        IsHidden = t.IsHidden,
        OwnerId = t.OwnerId,
        OwnerName = t.Owner.FullName,
        IsMine = t.OwnerId == me,
        CreatedAt = t.CreatedAt,
        UpdatedAt = t.UpdatedAt,
    };
}
