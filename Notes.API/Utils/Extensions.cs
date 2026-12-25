using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Notes.API.Authentication;
using Notes.API.Interfaces;
using Notes.API.Models.Responses;
using Notes.API.Models.Sync;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Utils;

public static class Extensions
{
    extension(HttpContext context)
    {
        /// <summary>
        ///     The client's IP address (after the forwarded headers are applied), with IPv4-mapped addresses shown as IPv4.
        /// </summary>
        public string? GetClientIpAddress()
        {
            var address = context.Connection.RemoteIpAddress;
            if (address is null)
                return null;

            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();

            return address.ToString();
        }

        /// <summary>
        ///     What the limits per address count by: the IPv4 address, or the /64 network of an IPv6 one, because a single device can use every address of its network.
        /// </summary>
        public string? GetRateLimitAddress()
        {
            var address = context.Connection.RemoteIpAddress;
            if (address is null || address.AddressFamily is not AddressFamily.InterNetworkV6 || address.IsIPv4MappedToIPv6)
                return context.GetClientIpAddress();

            var bytes = address.GetAddressBytes();
            Array.Clear(bytes, 8, 8);
            return $"{new IPAddress(bytes)}/64";
        }
    }

    extension(HttpResponse response)
    {
        /// <summary>
        ///     Writes an <see cref="ErrorResponse" /> body with the given status code.
        /// </summary>
        public Task WriteError(int statusCode, string code, string? message = null)
        {
            response.StatusCode = statusCode;
            return response.WriteAsJsonAsync(new ErrorResponse
                                             {
                                                 Code    = code,
                                                 Message = message
                                             },
                                             response.HttpContext.RequestAborted);
        }

        /// <summary>
        ///     Sets the Retry-After header in whole seconds, rounded up.
        /// </summary>
        public void SetRetryAfter(TimeSpan retryAfter)
            => response.Headers.RetryAfter = Math.Max(1, (int) Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
    }

    extension(ClaimsPrincipal principal)
    {
        public uint? GetUserId()
            => uint.TryParse(principal.FindFirstValue(SessionClaims.UserId), CultureInfo.InvariantCulture, out var id)
                   ? id
                   : null;

        public uint? GetSessionId()
            => uint.TryParse(principal.FindFirstValue(SessionClaims.SessionId), CultureInfo.InvariantCulture, out var id)
                   ? id
                   : null;

        public SessionKind? GetSessionKind()
            => Enum.TryParse<SessionKind>(principal.FindFirstValue(SessionClaims.SessionKind), out var kind)
                   ? kind
                   : null;

        public bool IsAdmin()
            => principal.FindFirstValue(SessionClaims.IsAdmin) == SessionClaims.True;

        public DateTime? GetReauthenticatedAt()
            => DateTime.TryParse(principal.FindFirstValue(SessionClaims.ReauthenticatedAt), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var reauthenticatedAt)
                   ? reauthenticatedAt
                   : null;
    }

    extension(NotesDbContext db)
    {
        /// <summary>
        ///     Reads a secret key from the state storage, creating it when it is missing.
        ///     <para>DOES NOT save changes to the database.</para>
        /// </summary>
        public async Task<byte[]> GetOrCreateKey(string stateKey, Func<byte[]> create, CancellationToken cancellationToken)
        {
            if (await db.GetStateValue<string>(stateKey, null, cancellationToken) is {} stored)
                return Convert.FromBase64String(stored);

            var created = create();
            await db.SetStateValue(stateKey, Convert.ToBase64String(created), cancellationToken);
            return created;
        }

        /// <summary>
        ///     Deletes the user's passkeys at once, with the notices about them.
        /// </summary>
        /// <param name="userId">The user.</param>
        /// <param name="deviceTime">Only those that this device added (<see cref="SessionDbo.GetDeviceTime" />), or null for all.</param>
        /// <param name="cancellationToken">Cancels the database access.</param>
        public async Task<int> DeletePasskeys(uint userId, DateTime? deviceTime, CancellationToken cancellationToken)
        {
            await db.DeleteNotices(userId, NoticeKind.PasskeyAdded, deviceTime, cancellationToken);
            return await db.Passkeys
                           .Where(p => p.UserId == userId && (deviceTime == null || p.DeviceTime == deviceTime))
                           .ExecuteDeleteAsync(cancellationToken);
        }

        /// <summary>
        ///     Disconnects the AI apps and access tokens that one of the user's devices added at once, with the notices about them. Those from before the device was stored
        ///     stay. The caller invalidates the session cache.
        /// </summary>
        /// <param name="userId">The user.</param>
        /// <param name="deviceTime">What stands for the device (<see cref="SessionDbo.GetDeviceTime" />).</param>
        /// <param name="cancellationToken">Cancels the database access.</param>
        public async Task<int> DeleteConnections(uint userId, DateTime deviceTime, CancellationToken cancellationToken)
        {
            await db.DeleteNotices(userId, NoticeKind.ConnectionAdded, deviceTime, cancellationToken);
            return await db.Sessions
                           .Where(s => s.UserId == userId && s.Kind == SessionKind.Connector && s.DeviceKnownSince == deviceTime)
                           .ExecuteDeleteAsync(cancellationToken);
        }

        private async Task DeleteNotices(uint userId, NoticeKind kind, DateTime? deviceTime, CancellationToken cancellationToken)
        {
            var notices = await db.Notices
                                  .Where(n => n.UserId == userId && n.Kind == kind && (deviceTime == null || n.CreatedAt == deviceTime))
                                  .ExecuteDeleteAsync(cancellationToken);

            if (notices > 0)
                await db.RaiseSyncRevision(userId, cancellationToken);
        }

        /// <summary>
        ///     The session that changes something, or null when it was revoked meanwhile.
        /// </summary>
        public async Task<PushSession?> GetPushSession(uint userId, uint sessionId, CancellationToken cancellationToken)
            => await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId, cancellationToken) is {} session
                   ? new PushSession(session.Id, session.Kind, session.DeviceName, session.UserAgent, SessionDbo.GetDeviceTime(session.DeviceKnownSince, session.CreatedAt))
                   : null;

        /// <summary>
        ///     Raises the user's sync revision at once, for changes without a revision of their own, such as the notices: the open pages pull when they hear of another
        ///     revision (<see cref="ISyncNotifier.Notify" />, after the commit).
        /// </summary>
        public Task<int> RaiseSyncRevision(uint userId, CancellationToken cancellationToken)
            => db.Users
                 .Where(u => u.Id == userId)
                 .ExecuteUpdateAsync(s => s.SetProperty(u => u.SyncRevision, u => u.SyncRevision + 1), cancellationToken);
    }

    extension(IQueryable<NoteDbo> notes)
    {
        /// <summary>
        ///     Loads what <see cref="SyncMaps.ToData(NoteDbo)" /> and <see cref="NoteDbo.IsShared" /> need to know about the sharing of the notes.
        /// </summary>
        public IQueryable<NoteDbo> IncludeSharing()
            => notes.Include(n => n.ReceivedShare!)
                    .ThenInclude(s => s.Owner)
                    .Include(n => n.Shares)
                    .Include(n => n.ShareLinks);
    }

    extension(DatabaseFacade database)
    {
        /// <summary>
        ///     Begins a deferred SQLite transaction (<c>BEGIN</c>, not <c>BEGIN IMMEDIATE</c>) and enlists the context in it.
        ///     Its reads share one WAL snapshot without blocking writers. Dispose it when done reading.
        /// </summary>
        public async Task<DbTransaction> BeginDeferredTransactionAsync(CancellationToken cancellationToken)
        {
            await database.OpenConnectionAsync(cancellationToken);

            var transaction = ((SqliteConnection) database.GetDbConnection()).BeginTransaction(true);
            await database.UseTransactionAsync(transaction, cancellationToken);
            return transaction;
        }
    }

    extension<T>(IEnumerable<T?> items) where T : class
    {
        /// <summary>
        ///     True when a JSON body had a null where an object belongs. Model validation doesn't check collection items.
        /// </summary>
        public bool ContainsNull()
            => items.Any(i => i is null);
    }

    extension(string? value)
    {
        /// <summary>
        ///     Cuts the string to at most <paramref name="maxLength" /> characters.
        /// </summary>
        public string? Truncate(int maxLength)
            => value is null || value.Length <= maxLength
                   ? value
                   : value[..maxLength];
    }
}