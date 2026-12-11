namespace Notes.Droid;

/// <summary>
///     GET /api/Info, which SettingsActivity uses to recognise a Notes server.
/// </summary>
public sealed class InfoResponse
{
    public required string Version { get; set; }

    public required int ProtocolVersion { get; set; }

    public required int MinProtocolVersion { get; set; }
}