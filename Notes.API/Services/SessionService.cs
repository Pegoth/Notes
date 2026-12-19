using System.Buffers.Text;
using System.Linq.Expressions;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Notes.API.Interfaces;
using Notes.API.Models.Auth;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Configs;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

public class SessionService
(
    IDbContextFactory<NotesDbContext> dbFactory,
    IMemoryCache                      cache,
    IOptionsMonitor<AuthConfig>       config,
    TimeProvider                      time
) : ISessionService
{
    public const string DefaultCookieName              = "__Host-notes_session";
    public const int    DefaultWebSessionDays          = 30;
    public const int    DefaultAppSessionDays          = 180;
    public const int    DefaultDeviceSessionDays       = 365;
    public const int    DefaultConnectorSessionDays    = 180;
    public const int    DefaultReauthenticationMinutes = 10;
    public const int    DefaultSessionCacheSeconds     = 60;

    private const int TokenBytes = 32;

    // LastSeenAt is written at most this often, and each write slides the expiry
    private static readonly TimeSpan RenewInterval = TimeSpan.FromHours(1);

    // Shorter for AI apps, whose last use is all the user sees of them
    private static readonly TimeSpan ConnectorRenewInterval = TimeSpan.FromMinutes(5);

    public string CookieName => config.CurrentValue.CookieName ?? DefaultCookieName;

    private long _generation;

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    private TimeSpan ReauthenticationWindow => TimeSpan.FromMinutes(config.CurrentValue.ReauthenticationMinutes ?? DefaultReauthenticationMinutes);

    #region Sessions
    public Task<SessionCreateResult> Create
    (
        uint              userId,
        SessionKind       kind,
        uint?             parentSessionId,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        CancellationToken cancellationToken
    )
        => Create(userId,
                  kind,
                  parentSessionId,
                  deviceName,
                  userAgent,
                  ipAddress,
                  null,
                  cancellationToken);

    public Task<SessionCreateResult> CreateConnection(uint userId, string name, ConnectionDbo connection, CancellationToken cancellationToken)
        => Create(userId,
                  SessionKind.Connector,
                  null,
                  name,
                  null,
                  null,
                  connection,
                  cancellationToken);

    private async Task<SessionCreateResult> Create
    (
        uint              userId,
        SessionKind       kind,
        uint?             parentSessionId,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        ConnectionDbo?    connection,
        CancellationToken cancellationToken
    )
    {
        var tokenBytes = RandomNumberGenerator.GetBytes(TokenBytes);
        var now        = UtcNow;
        var session = new SessionDbo
        {
            UserId          = userId,
            ParentSessionId = parentSessionId,
            Kind            = kind,
            TokenHash       = SHA256.HashData(tokenBytes),
            DeviceName = string.IsNullOrWhiteSpace(deviceName)
                             ? null
                             : deviceName.Trim().Truncate(100),
            UserAgent  = userAgent.Truncate(512),
            IpAddress  = ipAddress.Truncate(64),
            CreatedAt  = now,
            LastSeenAt = now,
            ExpiresAt  = now + GetLifetime(kind),
            ReauthenticatedAt = kind is SessionKind.Web or SessionKind.App
                                    ? now
                                    : null,
            Connection = connection
        };

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        return new(session.Id, Base64Url.EncodeToString(tokenBytes), session.ExpiresAt, session.ReauthenticatedAt);
    }

    public async Task<SessionValidationResult?> Validate(string token, SessionTokenType type, CancellationToken cancellationToken)
    {
        var hash = HashToken(token);
        return hash is null
                   ? null
                   : await Validate(GetCacheKey(hash), s => s.TokenHash == hash, type, cancellationToken);
    }

    public Task<SessionValidationResult?> ValidateConnection(uint sessionId, CancellationToken cancellationToken)
        => Validate($"session-id:{sessionId}", s => s.Id == sessionId, SessionTokenType.Connector, cancellationToken);

    private async Task<SessionValidationResult?> Validate(string key, Expression<Func<SessionDbo, bool>> predicate, SessionTokenType type, CancellationToken cancellationToken)
    {
        // Read the generation before the database, so a revoke that lands in between makes this entry stale
        var generation = Interlocked.Read(ref _generation);
        if (!cache.TryGetValue(key, out SessionInfo? session) || session is null || session.Generation != generation)
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            session = await db.Sessions
                              .Where(predicate)
                              .Select(s => new SessionInfo
                               {
                                   SessionId         = s.Id,
                                   UserId            = s.UserId,
                                   UserName          = s.User!.UserName,
                                   IsAdmin           = s.User.IsAdmin,
                                   Kind              = s.Kind,
                                   LastSeenAt        = s.LastSeenAt,
                                   ExpiresAt         = s.ExpiresAt,
                                   ReauthenticatedAt = s.ReauthenticatedAt
                               })
                              .FirstOrDefaultAsync(cancellationToken);

            if (session is null)
            {
                cache.Remove(key);
                return null;
            }

            session = session with { Generation = generation };
            SetCache(key, session);
        }

        if (GetTokenType(session.Kind) != type)
            return null;

        var now = UtcNow;
        if (session.ExpiresAt <= now)
            return null;

        var renewInterval = type is SessionTokenType.Connector
                                ? ConnectorRenewInterval
                                : RenewInterval;

        if (now - session.LastSeenAt < renewInterval)
            return new(session, false);

        // Slide the expiry
        var expiresAt = now + GetLifetime(session.Kind);
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            var updated = await db.Sessions
                                  .Where(s => s.Id == session.SessionId)
                                  .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastSeenAt, now)
                                                            .SetProperty(x => x.ExpiresAt, expiresAt),
                                                      cancellationToken);

            // Revoked in the meantime
            if (updated == 0)
            {
                cache.Remove(key);
                return null;
            }
        }

        session = session with
        {
            LastSeenAt = now,
            ExpiresAt = expiresAt
        };

        SetCache(key, session);

        return new(session, true);
    }

    public async Task<int> Revoke(Expression<Func<SessionDbo, bool>> predicate, CancellationToken cancellationToken)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        var count = await db.Sessions.Where(predicate).ExecuteDeleteAsync(cancellationToken);
        InvalidateCache();

        return count;
    }

    public async Task<DateTime> Reauthenticate(uint sessionId, CancellationToken cancellationToken)
    {
        var now = UtcNow;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await db.Sessions
                .Where(s => s.Id == sessionId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReauthenticatedAt, now), cancellationToken);

        InvalidateCache();

        return now + ReauthenticationWindow;
    }

    public bool IsFresh(DateTime? reauthenticatedAt)
        => GetFreshUntil(reauthenticatedAt) > UtcNow;

    public DateTime? GetFreshUntil(DateTime? reauthenticatedAt)
        => reauthenticatedAt + ReauthenticationWindow;

    public void InvalidateCache()
        => Interlocked.Increment(ref _generation);
    #endregion

    #region Cookie
    public void AppendCookie(HttpResponse response, string token, DateTime expiresAt)
        => response.Cookies.Append(CookieName, token, CreateCookieOptions(TimeSpan.FromSeconds(Math.Ceiling((expiresAt - UtcNow).TotalSeconds))));

    public void DeleteCookie(HttpResponse response)
        => response.Cookies.Delete(CookieName, CreateCookieOptions(null));

    private static CookieOptions CreateCookieOptions(TimeSpan? maxAge)
        => new()
        {
            HttpOnly    = true,
            Secure      = true,
            SameSite    = SameSiteMode.Strict,
            Path        = "/",
            IsEssential = true,

            // Always set, because the WebView drops session cookies when its process dies
            MaxAge = maxAge
        };
    #endregion

    #region Helpers
    private TimeSpan GetLifetime(SessionKind kind)
    {
        var auth = config.CurrentValue;
        return TimeSpan.FromDays(kind switch
        {
            SessionKind.App       => auth.AppSessionDays ?? DefaultAppSessionDays,
            SessionKind.Device    => auth.DeviceSessionDays ?? DefaultDeviceSessionDays,
            SessionKind.Connector => auth.ConnectorSessionDays ?? DefaultConnectorSessionDays,
            _                     => auth.WebSessionDays ?? DefaultWebSessionDays
        });
    }

    private static SessionTokenType GetTokenType(SessionKind kind)
        => kind switch
        {
            SessionKind.Device    => SessionTokenType.Device,
            SessionKind.Connector => SessionTokenType.Connector,
            _                     => SessionTokenType.Cookie
        };

    private void SetCache(string key, SessionInfo session)
    {
        var seconds = config.CurrentValue.SessionCacheSeconds ?? DefaultSessionCacheSeconds;
        if (seconds > 0)
            cache.Set(key, session, TimeSpan.FromSeconds(seconds));
    }

    private static string GetCacheKey(byte[] hash)
        => $"session:{Convert.ToHexString(hash)}";

    /// <summary>
    ///     A token is 32 random bytes in base64url. Returns the SHA-256 of those bytes, or null when the token is malformed.
    /// </summary>
    private static byte[]? HashToken(string token)
    {
        if (token.Length != Base64Url.GetEncodedLength(TokenBytes))
            return null;

        Span<byte> bytes = stackalloc byte[TokenBytes];
        if (!Base64Url.TryDecodeFromChars(token, bytes, out var written) || written != TokenBytes)
            return null;

        return SHA256.HashData(bytes);
    }
    #endregion
}