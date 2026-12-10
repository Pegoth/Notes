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
    ///     The default scheme: <see cref="Device" /> when the request has <c>Authorization: Device</c>, otherwise <see cref="Session" />.
    ///     <c>UseAuthentication</c> runs it before the rate limiter, so widget requests count per user, not per IP. It grants nothing by itself:
    ///     every policy authenticates again with its own scheme.
    /// </summary>
    public const string SessionOrDevice = nameof(SessionOrDevice);
}
