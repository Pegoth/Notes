using Notes.API.Models.Responses.Connections.Sub;

namespace Notes.API.Models.Responses.Connections;

/// <summary>
///     What the consent page shows for an AI app's request.
/// </summary>
public class ConnectionRequestResponse
{
    public required ConnectionClientData Client { get; set; }

    /// <summary>
    ///     The user's groups in their order.
    /// </summary>
    public required ConnectionGroupOptionData[] Groups { get; set; }

    /// <summary>
    ///     The user's connections of this app, most recently used first. Approving under the name of one replaces it.
    /// </summary>
    public required ConnectionData[] Connections { get; set; }
}
