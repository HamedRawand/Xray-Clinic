using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NasimXray.Api.Data;
using NasimXray.Api.Models;
using NasimXray.Api.Services;
using NasimXray.Shared.Dtos.Roles;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Controllers;

[ApiController]
[Route("api/custom-roles")]
[Authorize]
public class CustomRolesController(AppDbContext db, AuditService audit) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = nameof(Permission.ManageUsers))]
    public async Task<ActionResult<List<CustomRoleDto>>> GetAll()
    {
        var roles = await db.CustomRoles.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
        return roles.Select(ToDto).ToList();
    }

    [HttpPost]
    [Authorize(Policy = nameof(Permission.ManageRoles))]
    public async Task<ActionResult<CustomRoleDto>> Create(CustomRoleUpsertRequest request)
    {
        var problem = RoleProblem(request);
        if (problem is not null) return BadRequest(new { message = problem });

        // Nobody can create a role that holds more than they do (an Administrator holds everything).
        if (!PermissionGuard.Covers(PermissionGuard.OfCaller(User), request.Permissions))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = PermissionGuard.NotMore });

        var name = request.Name.Trim();
        var lowered = name.ToLower();
        if (await db.CustomRoles.AnyAsync(r => r.Name.ToLower() == lowered))
            return BadRequest(new { message = "A role with that name already exists." });

        var role = new CustomRole { Name = name, Description = request.Description?.Trim() };
        role.SetPermissions(request.Permissions.Distinct());
        db.CustomRoles.Add(role);
        await db.SaveChangesAsync();

        await audit.LogAsync(User.GetUserId(), "CustomRoleCreated", nameof(CustomRole), role.Id.ToString(), role.Name);
        return CreatedAtAction(nameof(GetAll), ToDto(role));
    }

    [HttpPut("{id}")]
    [Authorize(Policy = nameof(Permission.ManageRoles))]
    public async Task<ActionResult<CustomRoleDto>> Update(int id, CustomRoleUpsertRequest request)
    {
        var role = await db.CustomRoles.FirstOrDefaultAsync(r => r.Id == id);
        if (role is null) return NotFound();

        var problem = RoleProblem(request);
        if (problem is not null) return BadRequest(new { message = problem });

        // A role that holds more than the caller is not the caller's to change, and nothing can be added that the caller does not hold.
        var caller = PermissionGuard.OfCaller(User);
        if (!PermissionGuard.Covers(caller, role.GetPermissions()))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = PermissionGuard.NoTouch });
        if (!PermissionGuard.Covers(caller, request.Permissions))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = PermissionGuard.NotMore });

        var name = request.Name.Trim();
        var lowered = name.ToLower();
        if (await db.CustomRoles.AnyAsync(r => r.Id != id && r.Name.ToLower() == lowered))
            return BadRequest(new { message = "A role with that name already exists." });

        role.Name = name;
        role.Description = request.Description?.Trim();
        role.SetPermissions(request.Permissions.Distinct());
        await db.SaveChangesAsync();

        await audit.LogAsync(User.GetUserId(), "CustomRoleUpdated", nameof(CustomRole), role.Id.ToString(), role.Name);
        return ToDto(role);
    }

    private static string? RoleProblem(CustomRoleUpsertRequest request) =>
        InputRules.Text(request.Name, "The role name", 50, required: true)
        ?? InputRules.Text(request.Description, "The description", 200)
        ?? (request.Permissions.Any(p => !Enum.IsDefined(p)) ? "A permission is not valid." : null);

    private static CustomRoleDto ToDto(CustomRole r) => new()
    {
        Id = r.Id,
        Name = r.Name,
        Description = r.Description,
        Permissions = r.GetPermissions().ToList(),
        CreatedAt = r.CreatedAt,
    };
}
