namespace Notes.API.Models.Connections;

public static class ConnectorDefaults
{
    /// <summary>
    ///     The MCP endpoint.
    /// </summary>
    public const string McpPath = "/mcp";

    public const string WellKnownPath = "/.well-known";

    /// <summary>
    ///     Tells AI apps which OAuth server protects the MCP endpoint (RFC 9728).
    /// </summary>
    public const string ResourceMetadataPath = "/.well-known/oauth-protected-resource";

    public const string OAuthPath = "/api/OAuth";

    public const string AuthorizationPath = OAuthPath + "/Authorize";

    public const string TokenPath = OAuthPath + "/Token";

    public const string RevocationPath = OAuthPath + "/Revoke";

    /// <summary>
    ///     The web app's page that asks the user.
    /// </summary>
    public const string ConsentPath = "/connect";

    /// <summary>
    ///     The only OAuth scope. What a connection may do is stored with it instead, so it can be changed later.
    /// </summary>
    public const string Scope = "notes";

    /// <summary>
    ///     Starts every access token created in Settings, which tells it from an OAuth token.
    /// </summary>
    public const string AccessTokenPrefix = "notes_";
}
