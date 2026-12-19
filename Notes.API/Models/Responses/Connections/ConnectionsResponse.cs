using Notes.API.Models.Responses.Connections.Sub;

namespace Notes.API.Models.Responses.Connections;

public class ConnectionsResponse
{
    /// <summary>
    ///     False when the server doesn't let AI apps connect (<c>Mcp:Enabled</c>). Everything else is empty then.
    /// </summary>
    public required bool Enabled { get; set; }

    /// <summary>
    ///     The address to enter in the AI app.
    /// </summary>
    public string? McpUrl { get; set; }

    public required ConnectionClientData[] Clients { get; set; }

    /// <summary>
    ///     The user's groups in their order.
    /// </summary>
    public required ConnectionGroupOptionData[] Groups { get; set; }

    /// <summary>
    ///     The user's connections, most recently used first.
    /// </summary>
    public required ConnectionData[] Connections { get; set; }
}
