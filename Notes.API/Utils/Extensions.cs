using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Notes.API.Authentication;
using Notes.API.Models.Responses;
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