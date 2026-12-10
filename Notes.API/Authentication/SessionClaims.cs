namespace Notes.API.Authentication;

/// <summary>
///     The claim types set by <see cref="SessionAuthenticationHandler" />.
/// </summary>
public static class SessionClaims
{
    public const string UserId            = "userId";
    public const string SessionId         = "sessionId";
    public const string SessionKind       = "sessionKind";
    public const string UserName          = "userName";
    public const string IsAdmin           = "isAdmin";
    public const string ReauthenticatedAt = "reauthenticatedAt";

    /// <summary>
    ///     The value of <see cref="IsAdmin" /> for admins.
    /// </summary>
    public const string True = "true";
}