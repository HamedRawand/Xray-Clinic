using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NasimXray.Api.Data;
using NasimXray.Api.Models;
using NasimXray.Shared.Dtos.Auth;

namespace NasimXray.Api.Services;

public class AuthService(AppDbContext db, IOptions<JwtSettings> jwtOptions, UserStatusCache statusCache)
{
    // The id of the refresh token a session started with, carried inside its access token, so that changing a password can end
    // every OTHER session of the user while the one that changed it carries on.
    public const string SessionClaim = "rtid";

    private readonly JwtSettings _jwt = jwtOptions.Value;

    public async Task<LoginResponse?> LoginAsync(string username, string password)
    {
        var user = await db.Users
            .Include(u => u.CustomRole)
            .FirstOrDefaultAsync(u => u.Username == username);

        if (user is null || !user.IsActive)
            return null;

        // IsLocked is only set by an administrator's decision / an old lock-out now; wrong passwords no longer lock the account
        // (they are throttled per network address by LoginThrottle, which a stranger cannot use to shut a real user out).
        if (user.IsLocked)
            throw new InvalidOperationException("Account is locked. Contact an administrator.");

        if (!BCrypt.Net.BCrypt.Verify(password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;
            await db.SaveChangesAsync();
            return null;
        }

        if (user.FailedLoginAttempts != 0)
        {
            user.FailedLoginAttempts = 0;
            await db.SaveChangesAsync();
        }

        return await IssueTokensAsync(user);
    }

    // The id behind a typed user name (null when there is no such user) - only used to attach a failed sign-in to the right account in the audit log.
    public async Task<int?> FindUserIdAsync(string? username) =>
        string.IsNullOrWhiteSpace(username)
            ? null
            : await db.Users.AsNoTracking().Where(u => u.Username == username).Select(u => (int?)u.Id).FirstOrDefaultAsync();

    // Used by the client's idle-lock unlock screen — verifies identity without issuing new
    // tokens or touching MustChangePassword/lockout state (unlike login, this never changes the
    // existing session, it only confirms "yes, this is still the same person").
    public async Task<bool> VerifyPasswordAsync(int userId, string password)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        return user is not null && BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
    }

    public enum ChangeResult { Changed, WrongCurrentPassword, Rejected }

    // currentSessionId: the session that is changing the password stays signed in; all of the user's other sessions end.
    public async Task<(ChangeResult Result, string? Message)> ChangePasswordAsync(int userId, string currentPassword, string newPassword, int? currentSessionId)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null || !BCrypt.Net.BCrypt.Verify(currentPassword ?? string.Empty, user.PasswordHash))
            return (ChangeResult.WrongCurrentPassword, "Current password is incorrect.");

        var problem = PasswordPolicy.Validate(newPassword, user.Username);
        if (problem is not null) return (ChangeResult.Rejected, problem);
        if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
            return (ChangeResult.Rejected, "The new password must be different from the current one.");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword, workFactor: 12);
        user.MustChangePassword = false;
        await db.SaveChangesAsync();
        await RevokeRefreshTokensAsync(userId, exceptId: currentSessionId);
        statusCache.Invalidate(userId);
        return (ChangeResult.Changed, null);
    }

    public async Task AdminResetPasswordAsync(int userId, string newPassword)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword, workFactor: 12);
        user.MustChangePassword = true;
        user.IsLocked = false;
        user.FailedLoginAttempts = 0;
        await db.SaveChangesAsync();
        await RevokeRefreshTokensAsync(userId);     // whoever held the old password (or a session) is signed out
        statusCache.Invalidate(userId);
    }

    // Ends sessions: their refresh tokens stop working at once, and (through UserStatusCache) a deactivated or locked account's
    // access tokens stop working within moments.
    public async Task RevokeRefreshTokensAsync(int userId, int? exceptId = null)
    {
        var now = DateTime.UtcNow;
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null && (exceptId == null || t.Id != exceptId))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now));
    }

    public async Task<LoginResponse?> RefreshAsync(string refreshToken)
    {
        var tokenHash = HashToken(refreshToken);
        var stored = await db.RefreshTokens
            .Include(t => t.User).ThenInclude(u => u.CustomRole)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash);

        if (stored is null || !stored.IsActive)
            return null;

        // The account must still be allowed to sign in: a deactivated or locked user gets no new tokens, ever.
        if (!stored.User.IsActive || stored.User.IsLocked)
        {
            stored.RevokedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return null;
        }

        stored.RevokedAt = DateTime.UtcNow;
        return await IssueTokensAsync(stored.User);
    }

    private async Task<LoginResponse> IssueTokensAsync(User user)
    {
        var permissions = PermissionService.GetPermissions(user).ToList();

        var refreshTokenPlain = GenerateRefreshTokenValue();
        var refresh = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = HashToken(refreshTokenPlain),
            ExpiresAt = DateTime.UtcNow.AddDays(_jwt.RefreshTokenDays),
        };
        db.RefreshTokens.Add(refresh);
        await db.SaveChangesAsync();   // gives the refresh token its id, which the access token carries

        var accessTokenExpiresAt = DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes);
        var accessToken = CreateAccessToken(user, permissions, accessTokenExpiresAt, refresh.Id);

        return new LoginResponse
        {
            AccessToken = accessToken,
            RefreshToken = refreshTokenPlain,
            AccessTokenExpiresAt = accessTokenExpiresAt,
            UserId = user.Id,
            Username = user.Username,
            FullName = user.FullName,
            Role = user.Role,
            RoleDisplayName = user.RoleDisplayName,
            MustChangePassword = user.MustChangePassword,
            Permissions = permissions,
        };
    }

    private string CreateAccessToken(User user, List<Shared.Enums.Permission> permissions, DateTime expiresAt, int sessionId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new(ClaimTypes.Role, user.Role.ToString()),
            new(SessionClaim, sessionId.ToString()),
        };
        claims.AddRange(permissions.Select(p => new Claim("permission", p.ToString())));

        var key = new SymmetricSecurityKey(Convert.FromBase64String(_jwt.Secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string GenerateRefreshTokenValue() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    private static string HashToken(string token) =>
        Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
}
