namespace Notes.API.Models.Responses.Connections.Sub;

/// <summary>
///     An AI app that can be connected with OAuth.
/// </summary>
public class ConnectionClientData
{
    public required string Id { get; set; }

    public required string Name { get; set; }
}
