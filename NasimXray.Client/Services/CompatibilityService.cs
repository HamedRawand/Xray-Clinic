using NasimXray.Shared;

namespace NasimXray.Client.Services;

public sealed record CompatibilityResult(CompatibilityStatus Status, Version? Server, Version? ServerMinClient);

// Asks the server which version it is and compares it with this client (rules in NasimXray.Shared.Compatibility).
// Used by the sign-in screen (block / warn) and by the update window (do not offer an update the server cannot take yet).
public static class CompatibilityService
{
    // The server version seen by the most recent successful check (null until a check has worked).
    public static Version? LastServerVersion { get; private set; }

    public static Version CurrentClient =>
        Compatibility.Parse(System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString()) ?? new Version(0, 0, 0);

    public static async Task<CompatibilityResult> CheckAsync(string baseUrl, string? certificateThumbprint)
    {
        try
        {
            var info = await new ApiClient(baseUrl, certificateThumbprint).GetServerVersionAsync();
            var server = Compatibility.Parse(info?.Version);
            var minClient = Compatibility.Parse(info?.MinClientVersion);
            if (server is not null) LastServerVersion = server;
            return new CompatibilityResult(Compatibility.Evaluate(CurrentClient, server, minClient), server, minClient);
        }
        catch
        {
            return new CompatibilityResult(CompatibilityStatus.Unknown, null, null);
        }
    }

    // With the server address saved on this PC; Unknown when none is saved yet.
    public static Task<CompatibilityResult> CheckConfiguredAsync()
    {
        var settings = ClientSettings.Load();
        return string.IsNullOrWhiteSpace(settings.ServerBaseUrl)
            ? Task.FromResult(new CompatibilityResult(CompatibilityStatus.Unknown, null, null))
            : CheckAsync(settings.ServerBaseUrl, settings.ServerCertificateThumbprint);
    }

    // The sentence for the sign-in screen, in the active language; null when there is nothing to say.
    public static string? Describe(CompatibilityResult result, Func<string, string> text)
    {
        var client = $"{CurrentClient}";
        return result.Status switch
        {
            CompatibilityStatus.ServerTooOld => string.Format(text("Compat.ServerTooOld"), client, result.Server, Compatibility.RequiredServerVersion),
            CompatibilityStatus.ClientTooOld => string.Format(text("Compat.ClientTooOld"), client, result.Server, result.ServerMinClient),
            CompatibilityStatus.ServerOlder => string.Format(text("Compat.ServerOlder"), client, result.Server, Compatibility.RecommendedServerVersion),
            _ => null,
        };
    }

    // True when signing in must not be allowed (this client and that server cannot work together).
    public static bool Blocks(CompatibilityStatus status) => status is CompatibilityStatus.ServerTooOld or CompatibilityStatus.ClientTooOld;
}
