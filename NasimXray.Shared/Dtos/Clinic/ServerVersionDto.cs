namespace NasimXray.Shared.Dtos.Clinic;

// What GET api/system/version returns. A server from before the compatibility check existed (1.3.0 and older) sends only Version.
public class ServerVersionDto
{
    public string Version { get; set; } = string.Empty;
    // The oldest client this server works with (see Compatibility.MinClientVersion).
    public string? MinClientVersion { get; set; }
}
