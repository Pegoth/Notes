using Notes.API.Models.Connections;

namespace Notes.API.Models.Configs;

/// <summary>
///     Lets users connect their own AI apps: an MCP server on <c>/mcp</c>, with this server as its OAuth server. Read once at startup.
/// </summary>
public class McpConfig
{
    private const int MaxClientIdLength = 100;

    /// <summary>
    ///     Off by default.
    /// </summary>
    public bool? Enabled { get; set; }

    /// <summary>
    ///     The address the server is reached at from outside, such as <c>https://notes.example.com</c>.
    /// </summary>
    public string? PublicUrl { get; set; }

    /// <summary>
    ///     More AI apps by client id. An entry with the id of a built-in app replaces it.
    /// </summary>
    public Dictionary<string, McpClientConfig>? Clients { get; set; }

    public void Validate()
    {
        if (Enabled is not true)
            return;

        if (!Uri.TryCreate(PublicUrl, UriKind.Absolute, out var url)
         || url.Scheme != Uri.UriSchemeHttps && !(url.Scheme == Uri.UriSchemeHttp && url.IsLoopback)
         || url.PathAndQuery != "/"
         || url.Fragment.Length > 0
         || url.UserInfo.Length > 0)
            throw new InvalidOperationException("Mcp:PublicUrl must be the server's https address without a path, such as https://notes.example.com.");

        foreach (var (id, client) in Clients ?? [])
        {
            if (id.Length is 0 or > MaxClientIdLength || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
                throw new InvalidOperationException($"Mcp:Clients has an invalid client id: '{id}'. Use at most {MaxClientIdLength} letters, digits, '-', '_' and '.'.");

            if (client.RedirectUris is not { Length: > 0 })
                throw new InvalidOperationException($"Mcp:Clients:{id}:RedirectUris must have at least one address.");

            foreach (var redirectUri in client.RedirectUris)
                if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) || uri.IsFile || uri.Fragment.Length > 0)
                    throw new InvalidOperationException($"Mcp:Clients:{id}:RedirectUris contains an invalid address: '{redirectUri}'.");
        }
    }

    /// <summary>
    ///     The root address, which is also the OAuth issuer.
    /// </summary>
    public Uri GetPublicUri()
        => new(PublicUrl ?? throw new InvalidOperationException("Mcp:PublicUrl is missing."));

    /// <summary>
    ///     The address users give to their AI app. It is also the audience of the access tokens.
    /// </summary>
    public string GetMcpUrl()
        => new Uri(GetPublicUri(), ConnectorDefaults.McpPath).AbsoluteUri;

    /// <summary>
    ///     The built-in AI apps and the configured ones.
    /// </summary>
    public List<ConnectorClient> GetClients()
    {
        var configured = (Clients ?? []).Select(c => new ConnectorClient(c.Key,
                                                                         string.IsNullOrWhiteSpace(c.Value.Name)
                                                                             ? ConnectorClient.BuiltIn.FirstOrDefault(b => b.Id == c.Key)?.Name ?? c.Key
                                                                             : c.Value.Name.Trim(),
                                                                         c.Value.RedirectUris ?? [],
                                                                         string.IsNullOrEmpty(c.Value.Secret)
                                                                             ? null
                                                                             : c.Value.Secret))
                                        .ToList();

        return
        [
            .. ConnectorClient.BuiltIn.Where(b => configured.All(c => c.Id != b.Id)),
            .. configured
        ];
    }
}
