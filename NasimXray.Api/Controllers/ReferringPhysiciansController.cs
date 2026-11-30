using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NasimXray.Api.Data;
using NasimXray.Api.Models;
using NasimXray.Api.Services;
using NasimXray.Shared.Dtos.ReferringPhysicians;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Controllers;

[ApiController]
[Route("api/referring-physicians")]
[Authorize]
public class ReferringPhysiciansController(AppDbContext db, AuditService audit) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ReferringPhysicianDto>>> GetAll([FromQuery] bool includeInactive = false)
    {
        var query = db.ReferringPhysicians.AsNoTracking().AsQueryable();
        if (!includeInactive) query = query.Where(p => p.IsActive);
        var list = await query.OrderBy(p => p.Name).ToListAsync();
        return list.Select(ToDto).ToList();
    }

    [HttpPost]
    [Authorize(Policy = nameof(Permission.ManageReferringPhysicians))]
    public async Task<ActionResult<ReferringPhysicianDto>> Create(ReferringPhysicianUpsertRequest request)
    {
        if (request.Address is { Length: > ReferringPhysician.MaxAddressLength })
            return BadRequest(new { message = $"The address is too long ({ReferringPhysician.MaxAddressLength} characters at most)." });

        var entity = new ReferringPhysician
        {
            Name = request.Name,
            ClinicName = request.ClinicName,
            PhoneNumber = request.PhoneNumber,
            Address = Clean(request.Address),
            IsActive = request.IsActive,
        };
        db.ReferringPhysicians.Add(entity);
        await db.SaveChangesAsync();
        await audit.LogAsync(User.GetUserId(), "ReferringPhysicianCreated", nameof(ReferringPhysician), entity.Id.ToString(), entity.Name);
        return CreatedAtAction(nameof(GetAll), ToDto(entity));
    }

    [HttpPut("{id}")]
    [Authorize(Policy = nameof(Permission.ManageReferringPhysicians))]
    public async Task<ActionResult<ReferringPhysicianDto>> Update(int id, ReferringPhysicianUpsertRequest request)
    {
        if (request.Address is { Length: > ReferringPhysician.MaxAddressLength })
            return BadRequest(new { message = $"The address is too long ({ReferringPhysician.MaxAddressLength} characters at most)." });

        var entity = await db.ReferringPhysicians.FirstOrDefaultAsync(p => p.Id == id);
        if (entity is null) return NotFound();

        entity.Name = request.Name;
        entity.ClinicName = request.ClinicName;
        entity.PhoneNumber = request.PhoneNumber;
        entity.Address = Clean(request.Address);
        entity.IsActive = request.IsActive;
        await db.SaveChangesAsync();

        await audit.LogAsync(User.GetUserId(), "ReferringPhysicianUpdated", nameof(ReferringPhysician), entity.Id.ToString(), entity.Name);
        return ToDto(entity);
    }

    // Blank means "no address".
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ReferringPhysicianDto ToDto(ReferringPhysician p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        ClinicName = p.ClinicName,
        PhoneNumber = p.PhoneNumber,
        Address = p.Address,
        IsActive = p.IsActive,
    };
}
