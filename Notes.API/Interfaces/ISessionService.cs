using System.Linq.Expressions;
using Notes.API.Models.Auth;
using Notes.API.Models.Auth.Enums;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Interfaces;

/// <summary>
///     Creates, validates and revokes server-side sessions, and writes the session cookie.
/// </summary>
public interface ISessionService
{
    /// <summary>
    ///     The name of the session cookie (<c>Auth:CookieName</c>).
    /// </summary>
    string CookieName { get; }

    /// <summary>
    ///     Creates the session of a login, with a new random token. It counts as reauthenticated now. A login on a device that the user hasn't used before leaves a
    ///     notice for the user's other devices, and so does another login on a device whose notice wasn't answered with "it was me". An account's first login leaves none.
    /// </summary>
    /// <param name="userId">Who logged in.</param>
    /// <param name="kind">Web or App.</param>
    /// <param name="deviceName">The name that the app sends.</param>
    /// <param name="userAgent">The browser's user agent.</param>
    /// <param name="ipAddress">The client's address.</param>
    /// <param name="deviceKnownSince">What the device's cookie says (<see cref="Services.KnownDeviceService.GetKnownSince" />), null for a new device.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    Task<SessionCreateResult> CreateLogin
    (
        uint              userId,
        SessionKind       kind,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        DateTime?         deviceKnownSince,
        CancellationToken cancellationToken
    );

    /// <summary>
    ///     Creates the read-only session of an app's widgets, as a child of the app's session.
    /// </summary>
    Task<SessionCreateResult> CreateDevice
    (
        uint              userId,
        uint              parentSessionId,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        CancellationToken cancellationToken
    );

    /// <summary>
    ///     Creates the session of a connected AI app, with its permissions, and leaves a notice for the user's other devices. The app goes with the device that connected
    ///     it. The token is only of use for access tokens: OAuth connections are found by their id.
    /// </summary>
    /// <param name="userId">Whose notes the app may use.</param>
    /// <param name="approvingSessionId">The session that connects it.</param>
    /// <param name="name">The connection's name.</param>
    /// <param name="connection">The permissions, and the OAuth client.</param>
    /// <param name="replacedIds">
    ///     The connections that this one replaces, which the caller revokes afterwards. A notice that the same device left for one of them is replaced too.
    /// </param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    /// <returns>Null when the approving session was logged out meanwhile.</returns>
    Task<SessionCreateResult?> CreateConnection
    (
        uint                      userId,
        uint                      approvingSessionId,
        string                    name,
        ConnectionDbo             connection,
        IReadOnlyCollection<uint> replacedIds,
        CancellationToken         cancellationToken
    );

    /// <summary>
    ///     Resolves a token to its session, using the cache. Slides the expiry when the session was last seen more than an hour ago (5 minutes for AI apps).
    /// </summary>
    /// <param name="token">The token from the cookie or the Authorization header.</param>
    /// <param name="type">Where the token came from. Sessions of other kinds aren't accepted.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    /// <returns>Null when the token is malformed, unknown, expired or of the wrong kind, and while its device is waiting to be erased.</returns>
    Task<SessionValidationResult?> Validate(string token, SessionTokenType type, CancellationToken cancellationToken);

    /// <summary>
    ///     The session of a connected AI app by its id, which its OAuth tokens carry. Otherwise like <see cref="Validate" />.
    /// </summary>
    /// <returns>Null when the connection is gone or expired, or the session is of another kind.</returns>
    Task<SessionValidationResult?> ValidateConnection(uint sessionId, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes the matching sessions (their child sessions go by cascade) and invalidates the cache.
    /// </summary>
    /// <returns>The number of sessions matched (children not included).</returns>
    Task<int> Revoke(Expression<Func<SessionDbo, bool>> predicate, CancellationToken cancellationToken);

    /// <summary>
    ///     Revokes all of the user's sessions, connected AI apps included, except those of devices that are waiting to be erased: without its session a device can't
    ///     learn that it should delete its notes.
    /// </summary>
    /// <param name="userId">Whose sessions.</param>
    /// <param name="exceptSessionId">Kept, with its child sessions.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    /// <returns>The number of sessions revoked.</returns>
    Task<int> RevokeAll(uint userId, uint? exceptSessionId, CancellationToken cancellationToken);

    /// <summary>
    ///     Logs out a web or app session of the user, and keeps it for a year to tell its device to delete its notes. <see cref="Revoke" /> ends the wait. The passkeys and
    ///     AI apps that the device added go at once.
    /// </summary>
    /// <returns>False when the user has no such session.</returns>
    Task<bool> RequestErase(uint userId, uint sessionId, CancellationToken cancellationToken);

    /// <summary>
    ///     True when the token belongs to a device that is waiting to be erased. Only for tokens that <see cref="Validate" /> refused.
    /// </summary>
    Task<bool> IsEraseRequested(string token, SessionTokenType type, CancellationToken cancellationToken);

    /// <summary>
    ///     A device that was waiting to be erased deleted its notes: removes its sessions, and leaves a notice for the user's other devices.
    /// </summary>
    /// <returns>Whose device it was, or null when the token's device wasn't waiting (any more).</returns>
    Task<uint?> ConfirmErase(string token, SessionTokenType type, CancellationToken cancellationToken);

    /// <summary>
    ///     Marks the session as reauthenticated now.
    /// </summary>
    /// <returns>When the reauthentication stops being fresh.</returns>
    Task<DateTime> Reauthenticate(uint sessionId, CancellationToken cancellationToken);

    /// <summary>
    ///     True when <paramref name="reauthenticatedAt" /> is within the reauthentication window.
    /// </summary>
    bool IsFresh(DateTime? reauthenticatedAt);

    /// <summary>
    ///     When a session reauthenticated at <paramref name="reauthenticatedAt" /> stops being fresh, or null when it never was.
    /// </summary>
    DateTime? GetFreshUntil(DateTime? reauthenticatedAt);

    /// <summary>
    ///     Drops every cached session, so changed users and sessions are read again on their next request, and wakes the open pages, whose session may be gone.
    /// </summary>
    void InvalidateCache();

    /// <summary>
    ///     Sets the session cookie, with a Max-Age until <paramref name="expiresAt" />.
    /// </summary>
    void AppendCookie(HttpResponse response, string token, DateTime expiresAt);

    /// <summary>
    ///     Clears the session cookie.
    /// </summary>
    void DeleteCookie(HttpResponse response);
}