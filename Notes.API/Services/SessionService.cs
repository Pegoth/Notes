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
    ISyncNotifier                     notifier,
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

    // How long a lost device can take to come online and be erased
    private static readonly TimeSpan EraseWait = TimeSpan.FromDays(365);

    // LastSeenAt is written at most this often, and each write slides the expiry
    private static readonly TimeSpan RenewInterval = TimeSpan.FromHours(1);

    // Shorter for AI apps, whose last use is all the user sees of them
    private static readonly TimeSpan ConnectorRenewInterval = TimeSpan.FromMinutes(5);

    public string CookieName => config.CurrentValue.CookieName ?? DefaultCookieName;

    private long _generation;

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    private TimeSpan ReauthenticationWindow => TimeSpan.FromMinutes(config.CurrentValue.ReauthenticationMinutes ?? DefaultReauthenticationMinutes);

    #region Sessions
    public async Task<SessionCreateResult> CreateLogin
    (
        uint              userId,
        SessionKind       kind,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        DateTime?         deviceKnownSince,
        CancellationToken cancellationToken
    )
    {
        var now = UtcNow;
        var (session, token)      = NewSession(userId, kind, deviceName, now);
        session.UserAgent         = userAgent.Truncate(512);
        session.IpAddress         = ipAddress.Truncate(64);
        session.ReauthenticatedAt = now;
        session.DeviceKnownSince  = deviceKnownSince ?? now;

        await using var db          = await dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // The device's notice, when its first login wasn't answered with "it was me"
        var notice = deviceKnownSince is null
                         ? null
                         : await db.Notices
                                   .AsTracking()
                                   .FirstOrDefaultAsync(n => n.UserId == userId && n.Kind == NoticeKind.NewLogin && n.CreatedAt == deviceKnownSince, cancellationToken);

        // Without a session or anything stored there is nobody to tell, and nothing to protect yet. The revision doesn't tell: notices raise it too
        if (deviceKnownSince is null
         && await db.Users.AnyAsync(u => u.Id == userId && (u.Sessions.Any() || u.Notes.Any() || u.Groups.Any() || u.Dashboards.Any() || u.PurgedRevision > 0), cancellationToken))
        {
            notice = new()
            {
                UserId    = userId,
                Kind      = NoticeKind.NewLogin,
                CreatedAt = now
            };

            db.Notices.Add(notice);
        }

        if (notice is not null)
        {
            notice.DeviceName = session.DeviceName;
            notice.UserAgent  = session.UserAgent;
            notice.IpAddress  = session.IpAddress;
            notice.UpdatedAt  = now;
            notice.RejectedAt = null;
            notice.ReadAt     = null;

            await db.RaiseSyncRevision(userId, cancellationToken);
        }

        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (notice is not null)
            notifier.Notify(userId);

        return ToResult(session, token);
    }

    public Task<SessionCreateResult> CreateDevice
    (
        uint              userId,
        uint              parentSessionId,
        string?           deviceName,
        string?           userAgent,
        string?           ipAddress,
        CancellationToken cancellationToken
    )
    {
        var (session, token)    = NewSession(userId, SessionKind.Device, deviceName, UtcNow);
        session.ParentSessionId = parentSessionId;
        session.UserAgent       = userAgent.Truncate(512);
        session.IpAddress       = ipAddress.Truncate(64);

        return Save(session, token, cancellationToken);
    }

    public async Task<SessionCreateResult?> CreateConnection
    (
        uint                      userId,
        uint                      approvingSessionId,
        string                    name,
        ConnectionDbo             connection,
        IReadOnlyCollection<uint> replacedIds,
        CancellationToken         cancellationToken
    )
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        // Immediate transaction: logging out a stranger's or a lost device also disconnects the AI apps that it connected, so it may not connect one right after that
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var device = await db.Sessions.FirstOrDefaultAsync(s => s.Id == approvingSessionId && s.UserId == userId && s.EraseRequestedAt == null, cancellationToken);
        if (device is null)
            return null;

        var now        = UtcNow;
        var deviceTime = SessionDbo.GetDeviceTime(device.DeviceKnownSince, device.CreatedAt);
        var (session, token)     = NewSession(userId, SessionKind.Connector, name, now);
        session.Connection       = connection;
        session.DeviceKnownSince = deviceTime;

        // Saved first, because the notice needs its id
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        // Only this device's own: a stranger must not be able to take away another notice by connecting an app under the same name
        await db.Notices
                .Where(n => n.UserId == userId && n.Kind == NoticeKind.ConnectionAdded && n.CreatedAt == deviceTime && replacedIds.Contains(n.ConnectionId!.Value))
                .ExecuteDeleteAsync(cancellationToken);

        db.Notices.Add(new()
        {
            UserId         = userId,
            Kind           = NoticeKind.ConnectionAdded,
            DeviceName     = device.DeviceName,
            UserAgent      = device.UserAgent,
            IpAddress      = device.IpAddress,
            ConnectionId   = session.Id,
            ConnectionName = session.DeviceName,
            CreatedAt      = deviceTime,
            UpdatedAt      = now
        });

        await db.SaveChangesAsync(cancellationToken);
        await db.RaiseSyncRevision(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        notifier.Notify(userId);

        return ToResult(session, token);
    }

    private (SessionDbo Session, string Token) NewSession(uint userId, SessionKind kind, string? deviceName, DateTime now)
    {
        var tokenBytes = RandomNumberGenerator.GetBytes(TokenBytes);
        var session = new SessionDbo
        {
            UserId    = userId,
            Kind      = kind,
            TokenHash = SHA256.HashData(tokenBytes),
            DeviceName = string.IsNullOrWhiteSpace(deviceName)
                             ? null
                             : deviceName.Trim().Truncate(100),
            CreatedAt  = now,
            LastSeenAt = now,
            ExpiresAt  = now + GetLifetime(kind)
        };

        return (session, Base64Url.EncodeToString(tokenBytes));
    }

    private async Task<SessionCreateResult> Save(SessionDbo session, string token, CancellationToken cancellationToken)
    {
        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        return ToResult(session, token);
    }

    private static SessionCreateResult ToResult(SessionDbo session, string token)
        => new(session.Id, token, session.ExpiresAt, session.ReauthenticatedAt, session.DeviceKnownSince);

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
                              .Where(s => s.EraseRequestedAt == null && s.ParentSession!.EraseRequestedAt == null)
                              .Select(s => new SessionInfo
                               {
                                   SessionId         = s.Id,
                                   UserId            = s.UserId,
                                   UserName          = s.User!.UserName,
                                   IsAdmin           = s.User.IsAdmin,
                                   Kind              = s.Kind,
                                   LastSeenAt        = s.LastSeenAt,
                                   ExpiresAt         = s.ExpiresAt,
                                   ReauthenticatedAt = s.ReauthenticatedAt,
                                   DeviceKnownSince  = s.DeviceKnownSince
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
                                  .Where(s => s.Id == session.SessionId && s.EraseRequestedAt == null)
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

    public Task<int> RevokeAll(uint userId, uint? exceptSessionId, CancellationToken cancellationToken)
        => Revoke(s => s.UserId == userId
                    && s.EraseRequestedAt == null
                    && s.ParentSession!.EraseRequestedAt == null
                    && (exceptSessionId == null || s.Id != exceptSessionId && s.ParentSessionId != exceptSessionId),
                  cancellationToken);

    public async Task<bool> RequestErase(uint userId, uint sessionId, CancellationToken cancellationToken)
    {
        var now       = UtcNow;
        var expiresAt = now + EraseWait;

        await using var db          = await dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var found = await db.Sessions
                            .Where(s => s.Id == sessionId && s.UserId == userId && (s.Kind == SessionKind.Web || s.Kind == SessionKind.App))
                            .ExecuteUpdateAsync(s => s.SetProperty(x => x.EraseRequestedAt, x => x.EraseRequestedAt ?? now)
                                                      .SetProperty(x => x.ExpiresAt, expiresAt),
                                                cancellationToken);

        if (found == 0)
            return false;

        // The widget session can tell the device too, so it waits as long
        await db.Sessions
                .Where(s => s.ParentSessionId == sessionId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresAt, expiresAt), cancellationToken);

        // The passkeys and AI apps that it added are lost with it
        var device = await db.Sessions
                             .Where(s => s.Id == sessionId)
                             .Select(s => new
                              {
                                  s.DeviceKnownSince,
                                  s.CreatedAt
                              })
                             .FirstAsync(cancellationToken);

        var deviceTime = SessionDbo.GetDeviceTime(device.DeviceKnownSince, device.CreatedAt);
        await db.DeletePasskeys(userId, deviceTime, cancellationToken);
        await db.DeleteConnections(userId, deviceTime, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        InvalidateCache();

        return true;
    }

    public async Task<bool> IsEraseRequested(string token, SessionTokenType type, CancellationToken cancellationToken)
    {
        var hash = HashToken(token);
        if (hash is null)
            return false;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        return await FindWaitingForErase(db, hash, type, cancellationToken) is not null;
    }

    public async Task<uint?> ConfirmErase(string token, SessionTokenType type, CancellationToken cancellationToken)
    {
        var hash = HashToken(token);
        if (hash is null)
            return null;

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);

        // Immediate transaction: the page and the widget may confirm at the same time, and only one finds the session
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var session = await FindWaitingForErase(db, hash, type, cancellationToken);
        if (session is null)
            return null;

        var now = UtcNow;
        await db.Sessions.Where(s => s.Id == session.Id).ExecuteDeleteAsync(cancellationToken);
        db.Notices.Add(new()
        {
            UserId     = session.UserId,
            Kind       = NoticeKind.DeviceErased,
            DeviceName = session.DeviceName,
            UserAgent  = session.UserAgent,
            IpAddress  = session.IpAddress,
            CreatedAt  = now,
            UpdatedAt  = now
        });

        await db.RaiseSyncRevision(session.UserId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        InvalidateCache();

        return session.UserId;
    }

    /// <summary>
    ///     The login session of the token's device when it is waiting to be erased, or null. For a widget's token that is the session of its app.
    /// </summary>
    private static async Task<SessionDbo?> FindWaitingForErase(NotesDbContext db, byte[] hash, SessionTokenType type, CancellationToken cancellationToken)
    {
        var session = await db.Sessions
                              .Include(s => s.ParentSession)
                              .FirstOrDefaultAsync(s => s.TokenHash == hash, cancellationToken);

        if (session is null || GetTokenType(session.Kind) != type)
            return null;

        var login = session.ParentSession ?? session;
        return login.EraseRequestedAt is null
                   ? null
                   : login;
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
    {
        Interlocked.Increment(ref _generation);

        // The open pages don't ask by themselves
        notifier.NotifyAll();
    }
    #endregion

    #region Cookie
    public void AppendCookie(HttpResponse response, string token, DateTime expiresAt)
        => response.Cookies.Append(CookieName, token, CreateCookieOptions(TimeSpan.FromSeconds(Math.Ceiling((expiresAt - UtcNow).TotalSeconds))));

    public void DeleteCookie(HttpResponse response)
        => response.Cookies.Delete(CookieName, CreateCookieOptions(null));

    public static CookieOptions CreateCookieOptions(TimeSpan? maxAge)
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