namespace Notes.API.Models.Configs;

/// <summary>
///     An AI app that may sign users in, on top of the built-in ones.
/// </summary>
public class McpClientConfig
{
    /// <summary>
    ///     The name shown to users. Defaults to the client id.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    ///     The addresses the app may be sent back to after the sign-in. A loopback address without a port matches every port.
    /// </summary>
    public string[]? RedirectUris { get; set; }

    /// <summary>
    ///     Only for apps that insist on a client secret. PKCE is required either way.
    /// </summary>
    public string? Secret { get; set; }
}
