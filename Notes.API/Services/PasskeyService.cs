using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Notes.API.Interfaces;
using Notes.API.Models.Passkeys;
using Notes.API.Models.Passkeys.Enums;
using Notes.API.Models.Requests.Account;
using Notes.API.Models.Requests.Auth.Sub;
using Notes.API.Models.Responses.Auth;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     Passkeys: asking for one, checking its answer, and adding new ones. .NET's passkey handler does the cryptography, and <see cref="PasskeySetup" /> sets its rules.
///     A passkey belongs to the host name it was made on. Guesses need no lockout, because an answer can't be guessed.
/// </summary>
public class PasskeyService
(
    NotesDbContext           db,
    IPasskeyHandler<UserDbo> handler,
    IMemoryCache             cache,
    ISyncNotifier            notifier,
    TimeProvider             time,
    ILogger<PasskeyService>  logger
)
{
    private const int TicketBytes = 32;

    // Longer than the browser's prompt, to leave time for the two-factor code
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    #region Asking
    /// <summary>
    ///     Asks for a passkey of any user, who is known only from the answer.
    /// </summary>
    public Task<PasskeyOptionsResponse> StartLogin(HttpContext context)
        => Start(PasskeyPurpose.Login, null, null, context);

    /// <summary>
    ///     Asks for a passkey of the session's user.
    /// </summary>
    public Task<PasskeyOptionsResponse> StartReauthentication(UserDbo user, uint sessionId, HttpContext context)
        => Start(PasskeyPurpose.Reauthenticate, sessionId, user, context);

    private async Task<PasskeyOptionsResponse> Start(PasskeyPurpose purpose, uint? sessionId, UserDbo? user, HttpContext context)
    {
        var result = await handler.MakeRequestOptionsAsync(user, context);
        return Remember(purpose, sessionId, result.AssertionState, result.RequestOptionsJson);
    }

    /// <summary>
    ///     Asks for a new passkey. The caller has checked the password.
    /// </summary>
    public async Task<PasskeyOptionsResponse> StartAdding(UserDbo user, uint sessionId, HttpContext context)
    {
        var result = await handler.MakeCreationOptionsAsync(new()
                                                            {
                                                                Id          = PasskeyStore.GetHandle(user.Id),
                                                                Name        = user.UserName,
                                                                DisplayName = user.UserName
                                                            },
                                                            context);

        return Remember(PasskeyPurpose.Add, sessionId, result.AttestationState, result.CreationOptionsJson);
    }

    private PasskeyOptionsResponse Remember(PasskeyPurpose purpose, uint? sessionId, string? state, string options)
    {
        var id = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TicketBytes));
        cache.Set(GetTicketKey(id),
                  new PasskeyTicket
                  {
                      Purpose   = purpose,
                      SessionId = sessionId,
                      State     = state ?? throw new InvalidOperationException("The passkey handler returned no state."),
                      ExpiresAt = UtcNow + TicketLifetime
                  },
                  TicketLifetime);

        return new()
        {
            Id      = id,
            Options = options
        };
    }

    /// <summary>
    ///     The request that an answer belongs to. Null when it is unknown, used or expired, or was made for something else.
    /// </summary>
    private PasskeyTicket? FindTicket(string id, PasskeyPurpose purpose, uint? sessionId)
        => cache.TryGetValue(GetTicketKey(id), out PasskeyTicket? ticket)
        && ticket is not null
        && ticket.Purpose == purpose
        && ticket.SessionId == sessionId
        && ticket.ExpiresAt > UtcNow
               ? ticket
               : null;

    private static string GetTicketKey(string id)
        => $"passkey-ticket:{id}";
    #endregion

    #region Checking
    /// <summary>
    ///     Checks the answer of a passkey. Nothing changes until <see cref="Use" />, so the caller can still refuse it.
    /// </summary>
    /// <param name="purpose">What the passkey was asked for.</param>
    /// <param name="sessionId">The session that asked, null at login.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="context">The request, whose host name the passkey must belong to.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    public async Task<PasskeyCheckResult> Check(PasskeyPurpose purpose, uint? sessionId, PasskeyAnswerData answer, HttpContext context, CancellationToken cancellationToken)
    {
        if (FindTicket(answer.Id, purpose, sessionId) is not {} ticket)
            return new() { ErrorCode = ErrorCodes.PasskeyExpired };

        var result = await handler.PerformAssertionAsync(new()
        {
            HttpContext    = context,
            CredentialJson = answer.Credential,
            AssertionState = ticket.State
        });

        if (!result.Succeeded)
        {
            LogRefused(purpose, context, result.Failure.Message);
            return new()
            {
                ErrorCode = await IsKnown(answer.Credential, cancellationToken)
                                ? ErrorCodes.InvalidPasskey
                                : ErrorCodes.UnknownPasskey
            };
        }

        return new()
        {
            Ticket  = ticket,
            User    = result.User,
            Passkey = result.Passkey
        };
    }

    /// <summary>
    ///     Uses up a checked answer. False when another request was faster, or the passkey was deleted meanwhile.
    /// </summary>
    public async Task<bool> Use(PasskeyCheckResult check, CancellationToken cancellationToken)
    {
        if (check is not { Ticket: {} ticket, User.Id: var userId, Passkey: {} passkey } || !ticket.TryTake())
            return false;

        var now       = UtcNow;
        var id        = passkey.CredentialId;
        var signCount = passkey.SignCount;

        // The handler has compared the counter already. Again here, in case two answers of a copied passkey arrive at once
        return await db.Passkeys
                       .Where(p => p.UserId == userId && p.CredentialId == id && (p.SignCount < signCount || p.SignCount == 0 && signCount == 0))
                       .ExecuteUpdateAsync(s => s.SetProperty(p => p.SignCount, signCount)
                                                 .SetProperty(p => p.LastUsedAt, now),
                                           cancellationToken)
             > 0;
    }

    /// <summary>
    ///     Whether the server has the passkey, of any user. When it hasn't, the browser tells the password manager, which may delete it: so not when in doubt.
    /// </summary>
    private async Task<bool> IsKnown(string credential, CancellationToken cancellationToken)
    {
        try
        {
            using var json = JsonDocument.Parse(credential);
            var       id   = Base64Url.DecodeFromChars(json.RootElement.GetProperty("id").GetString());
            return id.Length == 0 || await db.Passkeys.AnyAsync(p => p.CredentialId == id, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return true;
        }
    }

    /// <summary>
    ///     Logs why an answer was refused, which the client isn't told. The reason can quote the answer, so it is kept short and on one line.
    /// </summary>
    private void LogRefused(PasskeyPurpose purpose, HttpContext context, string reason)
        => logger.LogInformation("Refused a passkey ({Purpose}) from {IpAddress}: {Reason}",
                                 purpose,
                                 context.GetClientIpAddress(),
                                 string.Concat(reason.Select(c => char.IsControl(c)
                                                                      ? ' '
                                                                      : c))
                                       .Truncate(300));
    #endregion

    #region Adding
    /// <summary>
    ///     Stores the new passkey of an answer, and leaves a notice for the user's other devices.
    /// </summary>
    /// <returns>The passkey, or the error.</returns>
    public async Task<(PasskeyDbo? Passkey, string? ErrorCode)> Add(uint userId, uint sessionId, PasskeyAddRequest request, HttpContext context, CancellationToken cancellationToken)
    {
        if (FindTicket(request.Passkey.Id, PasskeyPurpose.Add, sessionId) is not {} ticket)
            return (null, ErrorCodes.PasskeyExpired);

        var result = await handler.PerformAttestationAsync(new()
        {
            HttpContext      = context,
            CredentialJson   = request.Passkey.Credential,
            AttestationState = ticket.State
        });

        if (!result.Succeeded)
        {
            LogRefused(PasskeyPurpose.Add, context, result.Failure.Message);
            return (null, ErrorCodes.InvalidPasskey);
        }

        if (!ticket.TryTake())
            return (null, ErrorCodes.PasskeyExpired);

        // Immediate transaction: logging out a stranger's or a lost device also deletes the passkeys that it added, so it may not add one right after that
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var session = await db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.EraseRequestedAt == null, cancellationToken);
        if (session is null)
            return (null, ErrorCodes.PasskeyExpired);

        var now        = UtcNow;
        var deviceTime = SessionDbo.GetDeviceTime(session.DeviceKnownSince, session.CreatedAt);
        var passkey = new PasskeyDbo
        {
            UserId           = userId,
            CredentialId     = result.Passkey.CredentialId,
            PublicKey        = result.Passkey.PublicKey,
            SignCount        = result.Passkey.SignCount,
            Transports       = GetTransports(result.Passkey.Transports),
            IsBackupEligible = result.Passkey.IsBackupEligible,
            Name             = request.Name.Trim(),
            CreatedAt        = now,
            DeviceTime       = deviceTime
        };

        db.Passkeys.Add(passkey);
        db.Notices.Add(new()
        {
            UserId     = userId,
            Kind       = NoticeKind.PasskeyAdded,
            DeviceName = session.DeviceName,
            UserAgent  = session.UserAgent,
            IpAddress  = session.IpAddress,
            CreatedAt  = deviceTime,
            UpdatedAt  = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (IsStored(result.Passkey.CredentialId))
        {
            // Added by a concurrent request
            return (null, ErrorCodes.InvalidPasskey);
        }

        await db.RaiseSyncRevision(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        notifier.Notify(userId);

        return (passkey, null);
    }

    private bool IsStored(byte[] credentialId)
        => db.Passkeys.Any(p => p.CredentialId == credentialId);

    /// <summary>
    ///     The known ones, because the list comes from the browser and is sent back to it.
    /// </summary>
    private static List<string> GetTransports(string[]? transports)
        => (transports ?? []).Intersect(["ble", "cable", "hybrid", "internal", "nfc", "smart-card", "usb"]).ToList();
    #endregion
}