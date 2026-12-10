using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace NasimXray.Api.Services;

// Optional "Security" section of server.settings.json. The defaults are what a clinic should run with; a smaller BlockMinutes is
// only useful for testing.
public class SecuritySettings
{
    public const string SectionName = "Security";

    // Wrong passwords for one user name from one network address before that PAIR is blocked.
    public int LoginMaxFailures { get; set; } = 5;
    // Wrong passwords from one network address (any user names) before that address is blocked.
    public int AddressMaxFailures { get; set; } = 30;
    // Wrong guesses at the signed-in user's own password (the unlock screen) before that user + address is blocked.
    public int VerifyMaxFailures { get; set; } = 10;
    // Failures older than this are forgotten.
    public int WindowMinutes { get; set; } = 15;
    // How long a block lasts.
    public int BlockMinutes { get; set; } = 15;
}

// Slows down password guessing WITHOUT letting a stranger lock a real person out:
//  - the counter is kept per (user name + network address), so someone guessing the administrator's password from one PC
//    blocks only that PC for that user name - the administrator signing in from another PC is not affected;
//  - a block is temporary (it ends by itself), instead of locking the account until an administrator unlocks it;
//  - one address that keeps failing for many different user names is blocked as a whole.
// State is in memory (one server process); a restart of the service forgets it, which is harmless.
public sealed class LoginThrottle(IOptions<SecuritySettings> options)
{
    private readonly SecuritySettings _s = options.Value;
    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private long _nextCleanupTicks = DateTime.UtcNow.AddMinutes(5).Ticks;

    private sealed class Entry
    {
        public readonly object Gate = new();
        public readonly Queue<DateTime> Failures = new();
        public DateTime? BlockedUntil;
    }

    private static string Name(string? username)
    {
        var n = (username ?? string.Empty).Trim().ToLowerInvariant();
        return n.Length > 100 ? n[..100] : n;
    }

    private static string UserKey(string? username, string address) => $"u|{Name(username)}|{address}";
    private static string AddressKey(string address) => $"a|{address}";
    private static string VerifyKey(int userId, string address) => $"v|{userId}|{address}";

    // ---- sign-in ----------------------------------------------------------------------------------------------------

    // null = the attempt may go ahead; otherwise how long this caller still has to wait.
    public TimeSpan? LoginBlocked(string? username, string address) =>
        Longest(Remaining(UserKey(username, address)), Remaining(AddressKey(address)));

    // true when THIS failure started a block (so it can be written to the audit log once, not on every refused attempt).
    public bool LoginFailed(string? username, string address)
    {
        var userBlock = Register(UserKey(username, address), _s.LoginMaxFailures);
        var addressBlock = Register(AddressKey(address), _s.AddressMaxFailures);
        return userBlock || addressBlock;
    }

    public void LoginSucceeded(string? username, string address) => _entries.TryRemove(UserKey(username, address), out _);

    // The administrator's "Unlock" also lifts any temporary block on that user name, from every address.
    public void ClearUser(string? username)
    {
        var prefix = $"u|{Name(username)}|";
        foreach (var key in _entries.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList())
            _entries.TryRemove(key, out _);
    }

    // ---- unlock-screen password check ----------------------------------------------------------------------------------

    public TimeSpan? VerifyBlocked(int userId, string address) => Remaining(VerifyKey(userId, address));
    public void VerifyFailed(int userId, string address) => Register(VerifyKey(userId, address), _s.VerifyMaxFailures);
    public void VerifySucceeded(int userId, string address) => _entries.TryRemove(VerifyKey(userId, address), out _);

    // ---- internals --------------------------------------------------------------------------------------------------

    private static TimeSpan? Longest(TimeSpan? a, TimeSpan? b) =>
        a is null ? b : b is null ? a : (a > b ? a : b);

    private TimeSpan? Remaining(string key)
    {
        if (!_entries.TryGetValue(key, out var entry)) return null;
        lock (entry.Gate)
        {
            if (entry.BlockedUntil is not { } until) return null;
            var left = until - DateTime.UtcNow;
            if (left > TimeSpan.Zero) return left;
            entry.BlockedUntil = null;      // the block has run out: start again from zero
            entry.Failures.Clear();
            return null;
        }
    }

    private bool Register(string key, int limit)
    {
        Cleanup();
        var entry = _entries.GetOrAdd(key, _ => new Entry());
        lock (entry.Gate)
        {
            var now = DateTime.UtcNow;
            var window = TimeSpan.FromMinutes(Math.Max(1, _s.WindowMinutes));
            while (entry.Failures.Count > 0 && now - entry.Failures.Peek() > window) entry.Failures.Dequeue();
            entry.Failures.Enqueue(now);
            if (entry.Failures.Count >= Math.Max(1, limit))
            {
                var alreadyBlocked = entry.BlockedUntil is { } until && until > now;
                entry.BlockedUntil = now + TimeSpan.FromMinutes(Math.Max(1, _s.BlockMinutes));
                return !alreadyBlocked;
            }
            return false;
        }
    }

    // Keeps the table small when someone throws thousands of made-up user names at the server.
    private void Cleanup()
    {
        var now = DateTime.UtcNow;
        if (now.Ticks < Interlocked.Read(ref _nextCleanupTicks)) return;
        Interlocked.Exchange(ref _nextCleanupTicks, now.AddMinutes(5).Ticks);

        var window = TimeSpan.FromMinutes(Math.Max(1, _s.WindowMinutes));
        foreach (var (key, entry) in _entries)
        {
            lock (entry.Gate)
            {
                var stale = (entry.BlockedUntil is null || entry.BlockedUntil < now) &&
                            (entry.Failures.Count == 0 || now - entry.Failures.Peek() > window);
                if (stale) _entries.TryRemove(key, out _);
            }
        }
    }
}
