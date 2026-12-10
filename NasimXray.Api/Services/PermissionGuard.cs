using System.Security.Claims;
using NasimXray.Api.Models;
using NasimXray.Shared.Enums;

namespace NasimXray.Api.Services;

// Who may give what to whom. "May manage users" must not be a back door to full control: a user manager can only hand out
// permissions they hold themselves, and cannot touch an account (or a role) that holds more than they do. An Administrator holds
// every permission, so nothing is restricted for them.
public static class PermissionGuard
{
    public const string NotMore = "You cannot give a role that has more permissions than your own.";
    public const string NoTouch = "You cannot change an account or a role that has more permissions than you.";

    public static HashSet<Permission> OfCaller(ClaimsPrincipal user) =>
        user.FindAll("permission")
            .Select(c => Enum.TryParse<Permission>(c.Value, out var p) ? p : (Permission?)null)
            .Where(p => p.HasValue)
            .Select(p => p!.Value)
            .ToHashSet();

    // What an account can do: its custom role if it has one, otherwise the built-in permissions of its role.
    public static HashSet<Permission> Effective(UserRole role, CustomRole? custom) =>
        custom is not null ? custom.GetPermissions() : PermissionService.GetPermissions(new User { Role = role });

    public static bool Covers(HashSet<Permission> caller, IEnumerable<Permission> needed) => needed.All(caller.Contains);
}
