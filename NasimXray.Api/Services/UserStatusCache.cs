using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using NasimXray.Api.Data;

namespace NasimXray.Api.Services;

public sealed record UserStatus(bool Exists, bool IsActive, bool IsLocked, bool MustChangePassword);

// What the server needs to know about a signed-in user on EVERY request: is the account still active (a deactivated or locked
// user must lose access at once, not when the access token runs out) and does it still have to change its password. Looked up
// from the database at most every few seconds per user; whatever changes the account calls Invalidate so it takes effect
// immediately on this server.
public sealed class UserStatusCache(IServiceScopeFactory scopes)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(15);
    private readonly ConcurrentDictionary<int, (UserStatus Status, DateTime FetchedAt)> _cache = new();

    public async Task<UserStatus> GetAsync(int userId)
    {
        if (_cache.TryGetValue(userId, out var hit) && DateTime.UtcNow - hit.FetchedAt < Lifetime)
            return hit.Status;

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.IsLocked, u.MustChangePassword })
            .FirstOrDefaultAsync();

        var status = row is null
            ? new UserStatus(false, false, false, false)
            : new UserStatus(true, row.IsActive, row.IsLocked, row.MustChangePassword);
        _cache[userId] = (status, DateTime.UtcNow);
        return status;
    }

    public void Invalidate(int userId) => _cache.TryRemove(userId, out _);
}
