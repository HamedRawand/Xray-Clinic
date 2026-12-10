using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NasimXray.Api.Data;
using NasimXray.Api.Models;
using NasimXray.Api.Services;
using NasimXray.Shared.Dtos.Users;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Policy = nameof(Permission.ManageUsers))]
public class UsersController(AppDbContext db, AuditService audit, AuthService authService, LoginThrottle throttle, UserStatusCache statusCache) : ControllerBase
{
    private ObjectResult Refuse(string message) => StatusCode(StatusCodes.Status403Forbidden, new { message });

    [HttpGet]
    public async Task<ActionResult<List<UserDto>>> GetAll()
    {
        var users = await db.Users.AsNoTracking().Include(u => u.CustomRole).OrderBy(u => u.Username).ToListAsync();
        return users.Select(ToDto).ToList();
    }

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(UserCreateRequest request)
    {
        var username = request.Username?.Trim() ?? string.Empty;
        var problem = InputRules.Username(username) ?? InputRules.Text(request.FullName, "The full name", 100, required: true);
        if (problem is not null)
            return BadRequest(new { message = problem });
        if (!Enum.IsDefined(request.Role))
            return BadRequest(new { message = "The role is not valid." });

        CustomRole? customRole = null;
        if (request.CustomRoleId is { } roleId)
        {
            customRole = await db.CustomRoles.FirstOrDefaultAsync(r => r.Id == roleId);
            if (customRole is null) return BadRequest(new { message = "That role was not found." });
        }

        // A user manager can only hand out what they hold themselves (an Administrator holds everything).
        if (!PermissionGuard.Covers(PermissionGuard.OfCaller(User), PermissionGuard.Effective(request.Role, customRole)))
            return Refuse(PermissionGuard.NotMore);

        // User names are unique regardless of capital letters ("Dupe" and "dupe" would look like the same person).
        var lowered = username.ToLower();
        if (await db.Users.AnyAsync(u => u.Username.ToLower() == lowered))
            return BadRequest(new { message = "That username is already taken." });
        if (PasswordPolicy.Validate(request.Password, username) is { } passwordProblem)
            return BadRequest(new { message = passwordProblem });

        var user = new User
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password, workFactor: 12),
            FullName = request.FullName.Trim(),
            Role = request.Role,
            CustomRoleId = request.CustomRoleId,
            MustChangePassword = true,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        await audit.LogAsync(User.GetUserId(), "UserCreated", nameof(User), user.Id.ToString(),
            $"{user.Username}, role {customRole?.Name ?? user.Role.ToString()}");
        return CreatedAtAction(nameof(GetAll), await LoadDto(user.Id));
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<UserDto>> Update(int id, UserUpdateRequest request)
    {
        var user = await db.Users.Include(u => u.CustomRole).FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();

        if (InputRules.Text(request.FullName, "The full name", 100, required: true) is { } problem)
            return BadRequest(new { message = problem });
        if (!Enum.IsDefined(request.Role))
            return BadRequest(new { message = "The role is not valid." });

        CustomRole? newCustomRole = null;
        if (request.CustomRoleId is { } roleId)
        {
            newCustomRole = await db.CustomRoles.FirstOrDefaultAsync(r => r.Id == roleId);
            if (newCustomRole is null) return BadRequest(new { message = "That role was not found." });
        }

        var caller = PermissionGuard.OfCaller(User);
        if (!PermissionGuard.Covers(caller, PermissionGuard.Effective(user.Role, user.CustomRole)))
            return Refuse(PermissionGuard.NoTouch);                    // an account above yours is not yours to change
        var newPermissions = PermissionGuard.Effective(request.Role, newCustomRole);
        if (!PermissionGuard.Covers(caller, newPermissions))
            return Refuse(PermissionGuard.NotMore);                    // nor to raise anyone above yourself

        if (id == User.GetUserId() && !request.IsActive)
            return BadRequest(new { message = "You cannot deactivate your own account." });

        // Somebody must always be left who can manage users, or the clinic would lose control of its accounts.
        var othersWhoManage = (await db.Users.Include(u => u.CustomRole)
                .Where(u => u.Id != id && u.IsActive && !u.IsLocked).ToListAsync())
            .Any(u => PermissionGuard.Effective(u.Role, u.CustomRole).Contains(Permission.ManageUsers));
        var stillManages = request.IsActive && newPermissions.Contains(Permission.ManageUsers);
        if (!othersWhoManage && !stillManages)
            return BadRequest(new { message = "There must always be at least one active user who can manage users." });

        var wasActive = user.IsActive;
        var before = user.RoleDisplayName;
        var changes = new List<string>();
        if (user.FullName != request.FullName.Trim()) changes.Add("name changed");

        user.FullName = request.FullName.Trim();
        user.Role = request.Role;
        user.CustomRoleId = request.CustomRoleId;
        user.IsActive = request.IsActive;
        await db.SaveChangesAsync();

        // A deactivated user is signed out everywhere, now: refresh tokens are revoked and the account check on every request
        // (UserStatusCache) stops the access token that is still valid.
        if (wasActive && !user.IsActive)
            await authService.RevokeRefreshTokensAsync(user.Id);
        statusCache.Invalidate(user.Id);

        var after = (newCustomRole?.Name ?? request.Role.ToString());
        if (before != after) changes.Add($"role {before} -> {after}");
        if (wasActive != user.IsActive) changes.Add(user.IsActive ? "activated" : "deactivated");
        await audit.LogAsync(User.GetUserId(), "UserUpdated", nameof(User), user.Id.ToString(),
            $"{user.Username}: {(changes.Count == 0 ? "no change" : string.Join("; ", changes))}");
        return await LoadDto(user.Id);
    }

    [HttpPost("{id}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, ResetPasswordRequest request)
    {
        var target = await db.Users.AsNoTracking().Include(u => u.CustomRole).FirstOrDefaultAsync(u => u.Id == id);
        if (target is null)
            return NotFound();
        // Resetting an administrator's password would be taking the account over: only someone who holds all of its permissions may.
        if (!PermissionGuard.Covers(PermissionGuard.OfCaller(User), PermissionGuard.Effective(target.Role, target.CustomRole)))
            return Refuse(PermissionGuard.NoTouch);
        if (PasswordPolicy.Validate(request.NewPassword, target.Username) is { } passwordProblem)
            return BadRequest(new { message = passwordProblem });

        await authService.AdminResetPasswordAsync(id, request.NewPassword);
        await audit.LogAsync(User.GetUserId(), "UserPasswordReset", nameof(User), id.ToString(), target.Username);
        return NoContent();
    }

    [HttpPost("{id}/unlock")]
    public async Task<ActionResult<UserDto>> Unlock(int id)
    {
        var user = await db.Users.Include(u => u.CustomRole).FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound();
        if (!PermissionGuard.Covers(PermissionGuard.OfCaller(User), PermissionGuard.Effective(user.Role, user.CustomRole)))
            return Refuse(PermissionGuard.NoTouch);

        user.IsLocked = false;
        user.FailedLoginAttempts = 0;
        await db.SaveChangesAsync();
        throttle.ClearUser(user.Username);     // also lifts a temporary block after too many wrong passwords
        statusCache.Invalidate(user.Id);

        await audit.LogAsync(User.GetUserId(), "UserUnlocked", nameof(User), user.Id.ToString(), user.Username);
        return await LoadDto(user.Id);
    }

    private async Task<UserDto> LoadDto(int id) =>
        ToDto((await db.Users.AsNoTracking().Include(u => u.CustomRole).FirstAsync(u => u.Id == id)));

    private static UserDto ToDto(User u) => new()
    {
        Id = u.Id,
        Username = u.Username,
        FullName = u.FullName,
        Role = u.Role,
        CustomRoleId = u.CustomRoleId,
        CustomRoleName = u.CustomRole?.Name,
        RoleDisplayName = u.RoleDisplayName,
        IsActive = u.IsActive,
        IsLocked = u.IsLocked,
        MustChangePassword = u.MustChangePassword,
        CreatedAt = u.CreatedAt,
    };
}
