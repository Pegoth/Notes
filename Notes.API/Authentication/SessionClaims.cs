using System.Globalization;
using System.Security.Claims;
using Notes.API.Models.Auth;

namespace Notes.API.Authentication;

/// <summary>
///     The claim types set by <see cref="SessionAuthenticationHandler" /> and <see cref="ConnectorAuthenticationHandler" />.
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

    public static ClaimsIdentity CreateIdentity(SessionInfo session, string scheme)
    {
        List<Claim> claims =
        [
            new(UserId, session.UserId.ToString(CultureInfo.InvariantCulture)),
            new(SessionId, session.SessionId.ToString(CultureInfo.InvariantCulture)),
            new(SessionKind, session.Kind.ToString()),
            new(UserName, session.UserName),
            new(IsAdmin,
                session.IsAdmin
                    ? True
                    : "false")
        ];

        if (session.ReauthenticatedAt is not null)
            claims.Add(new(ReauthenticatedAt, session.ReauthenticatedAt.Value.ToString("O", CultureInfo.InvariantCulture)));

        return new(claims, scheme, UserName, null);
    }
}