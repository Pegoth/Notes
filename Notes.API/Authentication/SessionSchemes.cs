namespace Notes.API.Authentication;

public static class SessionSchemes
{
    /// <summary>
    ///     Web and app sessions, read from the session cookie.
    /// </summary>
    public const string Session = nameof(Session);

    /// <summary>
    ///     Widget device sessions, read from <c>Authorization: Device &lt;token&gt;</c>.
    /// </summary>
    public const string Device = nameof(Device);

    /// <summary>
    ///     Connected AI apps on the MCP endpoint, read from <c>Authorization: Bearer &lt;token&gt;</c>. Only registered when <c>Mcp:Enabled</c> is set.
    /// </summary>
    public const string Connector = nameof(Connector);

    /// <summary>
    ///     The default scheme: <see cref="Connector" /> on the MCP endpoint, <see cref="Device" /> when the request has <c>Authorization: Device</c>,
    ///     otherwise <see cref="Session" />. <c>UseAuthentication</c> runs it before the rate limiter, so these requests count per user, not per IP. It grants nothing by itself:
    ///     every policy authenticates again with its own scheme.
    /// </summary>
    public const string SessionOrDevice = nameof(SessionOrDevice);
}