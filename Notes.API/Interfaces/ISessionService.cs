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
    ///     Creates a session with a new random token. Web and app sessions count as reauthenticated now.
    /// </summary>
    Task<SessionCreateResult> Create
    (
        uint              userId,
        SessionKind       kind,
        uint?             parentSessionId,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        CancellationToken cancellationToken
    );

    /// <summary>
    ///     Creates the session of a connected AI app, with its permissions. The token is only of use for access tokens: OAuth connections are found by their id.
    /// </summary>
    Task<SessionCreateResult> CreateConnection(uint userId, string name, ConnectionDbo connection, CancellationToken cancellationToken);

    /// <summary>
    ///     Resolves a token to its session, using the cache. Slides the expiry when the session was last seen more than an hour ago (5 minutes for AI apps).
    /// </summary>
    /// <param name="token">The token from the cookie or the Authorization header.</param>
    /// <param name="type">Where the token came from. Sessions of other kinds aren't accepted.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    /// <returns>Null when the token is malformed, unknown, expired or of the wrong kind.</returns>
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
    ///     Drops every cached session, so changed users and sessions are read again on their next request.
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