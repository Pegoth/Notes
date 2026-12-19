namespace Notes.API.Models.Responses.Connections.Sub;

/// <summary>
///     A group whose access can be chosen.
/// </summary>
public class ConnectionGroupOptionData
{
    public required Guid Id { get; set; }

    public required string Name { get; set; }
}
