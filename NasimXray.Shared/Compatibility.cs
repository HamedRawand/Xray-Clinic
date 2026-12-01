namespace NasimXray.Shared;

// Which client versions work with which server versions. Both programs are updated separately (the client offers its own
// update, the server is installed by hand), so either one can be ahead of the other. Each side checks the other when a PC
// connects and says so plainly instead of misbehaving quietly.
//
// UPDATE THESE THREE VALUES AT EVERY RELEASE (see deploy\RELEASE_CHECKLIST.md):
//   RequiredServerVersion    the oldest server this client can work with at all (older: the client refuses to sign in)
//   RecommendedServerVersion the server version this client was built with (older: it warns that some features will not work)
//   MinClientVersion         the oldest client this server still works with (older client: it must be updated first)
public static class Compatibility
{
    public const string RequiredServerVersion = "1.2.0";
    public const string RecommendedServerVersion = "1.3.1";
    public const string MinClientVersion = "1.2.0";

    // Three-part version (1.3.0); "1.3.0.0" and "v1.3.0" are accepted. Null when the text is not a version.
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    public static CompatibilityStatus Evaluate(Version client, Version? server, Version? serverMinClient)
    {
        if (server is null) return CompatibilityStatus.Unknown;                       // could not ask: do not block anybody
        if (server < Parse(RequiredServerVersion)) return CompatibilityStatus.ServerTooOld;
        if (serverMinClient is not null && Normalise(client) < serverMinClient) return CompatibilityStatus.ClientTooOld;
        if (server < Parse(RecommendedServerVersion)) return CompatibilityStatus.ServerOlder;
        return CompatibilityStatus.Ok;
    }

    private static Version Normalise(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}

public enum CompatibilityStatus
{
    Unknown,        // the server could not be asked (offline, old address): nothing is blocked
    Ok,
    ServerOlder,    // works, but some features of this client need a newer server: warn, allow sign-in
    ServerTooOld,   // this client cannot work with that server: block sign-in, tell the administrator to update the server
    ClientTooOld,   // the server needs a newer client than this one: block sign-in, update this PC
}
