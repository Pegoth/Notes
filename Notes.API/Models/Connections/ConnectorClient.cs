namespace Notes.API.Models.Connections;

/// <summary>
///     An AI app that may sign users in with OAuth.
/// </summary>
/// <param name="Id">The OAuth client id. Users enter it in the AI app.</param>
/// <param name="Name">The name shown to users.</param>
/// <param name="RedirectUris">The addresses the app may be sent back to after the sign-in.</param>
/// <param name="Secret">The client secret, or null for a public client.</param>
public sealed record ConnectorClient(string Id, string Name, IReadOnlyList<string> RedirectUris, string? Secret = null)
{
    /// <summary>
    ///     The apps every server knows. The loopback addresses have no port, so they match the port the app listens on.
    /// </summary>
    public static IReadOnlyList<ConnectorClient> BuiltIn { get; } =
    [
        new("claude", "Claude", ["https://claude.ai/api/mcp/auth_callback"]),
        new("claude-code", "Claude Code", ["http://localhost/callback", "http://127.0.0.1/callback"]),
        new("chatgpt", "ChatGPT", ["https://chatgpt.com/connector_platform_oauth_redirect"])
    ];
}
