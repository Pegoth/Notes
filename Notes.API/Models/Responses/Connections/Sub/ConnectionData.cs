using Notes.API.Models.Requests.Connections.Sub;

namespace Notes.API.Models.Responses.Connections.Sub;

public class ConnectionData
{
    /// <summary>
    ///     The id of the connection's session, which the note versions of its edits have too.
    /// </summary>
    public required uint Id { get; set; }

    public required string Name { get; set; }

    /// <summary>
    ///     Null for access tokens.
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    ///     The AI app's name. Null for access tokens.
    /// </summary>
    public string? ClientName { get; set; }

    public required ConnectionPermissionsData Permissions { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     Written every few minutes at most.
    /// </summary>
    public required DateTime LastSeenAt { get; set; }

    /// <summary>
    ///     Moves on with every use.
    /// </summary>
    public required DateTime ExpiresAt { get; set; }
}
