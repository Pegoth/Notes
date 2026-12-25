using Microsoft.EntityFrameworkCore;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     The notices about the account (new logins, erased devices, new passkeys and new AI apps) and about shared notes: who sees them, and who may answer them.
///     <see cref="ISessionService" />, <see cref="PasskeyService" /> and <see cref="LinkedNotesService" /> write them.
///     Those about shared notes are the same on all devices. For those about the account, someone who got in with the user's password must not be able to hide it. So a device never sees the notices of its own first login, passkeys and AI apps, also after logging in
///     again, and only devices that were known before a notice can answer it, or mark it as read, for all devices. For a newer one the client does it on that device alone.
/// </summary>
public class NoticeService
(
    NotesDbContext         db,
    ISessionService        sessions,
    SharingService         sharing,
    ISyncNotifier          notifier,
    TimeProvider           time,
    ILogger<NoticeService> logger
)
{
    /// <summary>
    ///     The newest ones of each sort, if there are more. Each is counted apart, so neither invitations nor the access tokens that a stranger can make in no time can push
    ///     out the notice of a login.
    /// </summary>
    public const int MaxNotices = 100;

    /// <summary>
    ///     AI apps, the rest about the account, and those about shared notes.
    /// </summary>
    public const int Sorts = 3;

    private static readonly NoticeKind[] AccountKinds = [NoticeKind.NewLogin, NoticeKind.DeviceErased, NoticeKind.PasskeyAdded, NoticeKind.ConnectionAdded];

    /// <summary>
    ///     The notices that the session's device should show, newest first.
    /// </summary>
    public async Task<NoticeData[]> Get(uint userId, uint sessionId, CancellationToken cancellationToken)
    {
        if (await GetDevice(sessionId, cancellationToken) is not {} device)
            return [];

        var visible = GetVisible(userId, device);
        return (await GetNewest(visible.Where(n => AccountKinds.Contains(n.Kind) && n.Kind != NoticeKind.ConnectionAdded), cancellationToken))
              .Concat(await GetNewest(visible.Where(n => n.Kind == NoticeKind.ConnectionAdded), cancellationToken))
              .Concat(await GetNewest(visible.Where(n => !AccountKinds.Contains(n.Kind)), cancellationToken))
              .OrderByDescending(n => n.At)
              .ThenByDescending(n => n.Id)
              .ToArray();
    }

    private static Task<List<NoticeData>> GetNewest(IQueryable<NoticeDbo> notices, CancellationToken cancellationToken)
        => notices.OrderByDescending(n => n.UpdatedAt)
                  .ThenByDescending(n => n.Id)
                  .Take(MaxNotices)
                  .Select(n => new NoticeData
                   {
                       Id             = n.Id,
                       Kind           = n.Kind,
                       DeviceName     = n.DeviceName,
                       UserAgent      = n.UserAgent,
                       IpAddress      = n.IpAddress,
                       At             = n.UpdatedAt,
                       Read           = n.ReadAt != null,
                       ShareId        = n.ShareId,
                       NoteId         = n.NoteId,
                       UserName       = n.UserName,
                       NoteTitle      = n.NoteTitle,
                       ConnectionName = n.ConnectionName,
                       CanEdit = n.Kind == NoticeKind.ShareInvited
                                     ? n.Share!.CanEdit
                                     : null,
                       ExpiresAt = n.Share!.ExpiresAt,
                       EndReason = n.Share.EndReason
                   })
                  .ToListAsync(cancellationToken);

    /// <summary>
    ///     Marks notices as read on all devices. Those that the session's device may not answer for the others stay as they are, and so do unknown ones.
    /// </summary>
    public async Task MarkAsRead(uint userId, uint sessionId, uint[] noticeIds, CancellationToken cancellationToken)
    {
        if (await GetDevice(sessionId, cancellationToken) is not {} device)
            return;

        var now = time.GetUtcNow().UtcDateTime;
        var read = await GetVisible(userId, device)
                        .Where(n => noticeIds.Contains(n.Id)
                                 && n.ReadAt == null
                                 && (!AccountKinds.Contains(n.Kind) || device.KnownSince == null || device.KnownSince < n.CreatedAt))
                        .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken);

        if (read > 0)
            await TellPages(userId, cancellationToken);
    }

    /// <summary>
    ///     Answers a notice. Dismissing an invitation declines it.
    /// </summary>
    /// <returns>False when the session's device has no such notice, or the notice no such answer.</returns>
    public async Task<bool> Answer(uint userId, uint sessionId, uint noticeId, NoticeAnswer answer, CancellationToken cancellationToken)
    {
        if (await GetDevice(sessionId, cancellationToken) is not {} device)
            return false;

        var notice = await GetVisible(userId, device).FirstOrDefaultAsync(n => n.Id == noticeId, cancellationToken);
        if (notice is null
         || answer is NoticeAnswer.LogOut && notice.Kind is not NoticeKind.NewLogin
         || answer is NoticeAnswer.Disconnect && notice.Kind is not NoticeKind.ConnectionAdded)
            return false;

        // The notice goes with the invitation. One that was withdrawn or answered meanwhile took it along
        if (notice is { Kind: NoticeKind.ShareInvited, ShareId: {} shareId })
            return await sharing.Decline(userId, sessionId, shareId, cancellationToken) is null;

        // Every session of the device, because it can have logged in more than once. One that waits for the device to be erased is logged out already, and must stay
        // The AI apps that it connected have its time, so they end with them
        if (answer is NoticeAnswer.LogOut)
        {
            await sessions.Revoke(s => s.UserId == userId && s.DeviceKnownSince == notice.CreatedAt && s.EraseRequestedAt == null, cancellationToken);

            // After the sessions, which could add another one
            await db.DeletePasskeys(userId, notice.CreatedAt, cancellationToken);
            await db.DeleteConnections(userId, notice.CreatedAt, cancellationToken);
            await sharing.EndSharedByDevice(userId, notice.CreatedAt, cancellationToken);
        }

        // Any device may, because it could in Settings too. The app can be gone already, which is no error
        if (answer is NoticeAnswer.Disconnect)
            await sessions.Revoke(s => s.Id == notice.ConnectionId && s.UserId == userId && s.Connection != null, cancellationToken);

        if (!AccountKinds.Contains(notice.Kind) || device.KnownSince is null || device.KnownSince < notice.CreatedAt)
        {
            // Not when the device logged in again meanwhile: that login wasn't what the user answered
            var answered = db.Notices.Where(n => n.Id == noticeId && n.UpdatedAt == notice.UpdatedAt);
            if (answer is NoticeAnswer.LogOut)
            {
                var now = time.GetUtcNow().UtcDateTime;
                await answered.ExecuteUpdateAsync(s => s.SetProperty(n => n.RejectedAt, now), cancellationToken);
            }
            else
                await answered.ExecuteDeleteAsync(cancellationToken);

            await TellPages(userId, cancellationToken);
        }

        logger.LogInformation("User {UserId} answered notice {NoticeId} ({Kind}) with {Answer}.", userId, noticeId, notice.Kind, answer);

        return true;
    }

    /// <summary>
    ///     Makes the open pages of the user load the notices again.
    /// </summary>
    private async Task TellPages(uint userId, CancellationToken cancellationToken)
    {
        await db.RaiseSyncRevision(userId, cancellationToken);
        notifier.Notify(userId);
    }

    /// <summary>
    ///     What the device may see: not the account notices that it caused itself, and no invitation whose time is over.
    /// </summary>
    private IQueryable<NoticeDbo> GetVisible(uint userId, Device device)
    {
        var deviceTime = SessionDbo.GetDeviceTime(device.KnownSince, device.CreatedAt);
        var now        = time.GetUtcNow().UtcDateTime;
        return db.Notices.Where(n => n.UserId == userId
                                  && (AccountKinds.Contains(n.Kind)
                                          ? n.RejectedAt == null && n.CreatedAt != deviceTime
                                          : n.ShareId == null || n.Share!.ExpiresAt == null || n.Share.ExpiresAt > now));
    }

    /// <summary>
    ///     The device of the session, or null when the session was revoked during the request.
    /// </summary>
    private Task<Device?> GetDevice(uint sessionId, CancellationToken cancellationToken)
        => db.Sessions
             .Where(s => s.Id == sessionId)
             .Select(s => new Device(s.DeviceKnownSince, s.CreatedAt))
             .FirstOrDefaultAsync(cancellationToken);

    /// <param name="KnownSince">When the user first logged in on it. Null for sessions from before there were notices.</param>
    /// <param name="CreatedAt">When its session began.</param>
    private sealed record Device(DateTime? KnownSince, DateTime CreatedAt);
}