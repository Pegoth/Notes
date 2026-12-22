using Microsoft.EntityFrameworkCore;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     The notices about new logins, erased devices and new passkeys: who sees them, and who may answer them. <see cref="ISessionService" /> and
///     <see cref="PasskeyService" /> write them.
///     Someone who got in with the user's password must not be able to hide it. So a device never sees the notices of its own first login and passkeys, also after logging in
///     again, and only devices that were known before a notice can answer it for all devices. For a newer one the client hides it on that device alone.
/// </summary>
public class NoticeService(NotesDbContext db, ISessionService sessions, TimeProvider time, ILogger<NoticeService> logger)
{
    /// <summary>
    ///     The newest ones, if there are more.
    /// </summary>
    public const int MaxNotices = 20;

    /// <summary>
    ///     The notices that the session's device should show, oldest first.
    /// </summary>
    public async Task<NoticeData[]> Get(uint userId, uint sessionId, CancellationToken cancellationToken)
    {
        if (await GetDevice(sessionId, cancellationToken) is not {} device)
            return [];

        var notices = await GetVisible(userId, device)
                           .OrderByDescending(n => n.UpdatedAt)
                           .ThenByDescending(n => n.Id)
                           .Take(MaxNotices)
                           .Select(n => new NoticeData
                            {
                                Id         = n.Id,
                                Kind       = n.Kind,
                                DeviceName = n.DeviceName,
                                UserAgent  = n.UserAgent,
                                IpAddress  = n.IpAddress,
                                At         = n.UpdatedAt
                            })
                           .ToArrayAsync(cancellationToken);

        Array.Reverse(notices);
        return notices;
    }

    /// <summary>
    ///     Answers a notice. When <paramref name="logOut" /> is set, it also logs the new device out and deletes the passkeys that it added.
    /// </summary>
    /// <returns>False when the session's device has no such notice.</returns>
    public async Task<bool> Answer(uint userId, uint sessionId, uint noticeId, bool logOut, CancellationToken cancellationToken)
    {
        if (await GetDevice(sessionId, cancellationToken) is not {} device)
            return false;

        var notice = await GetVisible(userId, device).FirstOrDefaultAsync(n => n.Id == noticeId, cancellationToken);
        if (notice is null || logOut && notice.Kind is not NoticeKind.NewLogin)
            return false;

        // Every session of the device, because it can have logged in more than once. One that waits for the device to be erased is logged out already, and must stay
        if (logOut)
        {
            await sessions.Revoke(s => s.UserId == userId && s.DeviceKnownSince == notice.CreatedAt && s.EraseRequestedAt == null, cancellationToken);

            // After the sessions, which could add another one
            await db.DeletePasskeys(userId, notice.CreatedAt, cancellationToken);
        }

        if (device.KnownSince is null || device.KnownSince < notice.CreatedAt)
        {
            // Not when the device logged in again meanwhile: that login wasn't what the user answered
            var answered = db.Notices.Where(n => n.Id == noticeId && n.UpdatedAt == notice.UpdatedAt);
            if (logOut)
            {
                var now = time.GetUtcNow().UtcDateTime;
                await answered.ExecuteUpdateAsync(s => s.SetProperty(n => n.RejectedAt, now), cancellationToken);
            }
            else
                await answered.ExecuteDeleteAsync(cancellationToken);
        }

        logger.LogInformation("User {UserId} answered notice {NoticeId} ({Kind}, logged out: {LoggedOut}).", userId, noticeId, notice.Kind, logOut);

        return true;
    }

    private IQueryable<NoticeDbo> GetVisible(uint userId, Device device)
    {
        var deviceTime = SessionDbo.GetDeviceTime(device.KnownSince, device.CreatedAt);
        return db.Notices.Where(n => n.UserId == userId && n.RejectedAt == null && n.CreatedAt != deviceTime);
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