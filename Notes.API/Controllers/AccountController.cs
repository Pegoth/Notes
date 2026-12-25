using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Requests.Account;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Account.Sub;
using Notes.API.Models.Sync;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AccountController
(
    NotesDbContext             db,
    ISessionService            sessions,
    PasswordService            passwords,
    NoticeService              notices,
    SharingService             sharing,
    LinkedNotesService         linkedNotes,
    TimeProvider               time,
    ILogger<AccountController> logger
) : ControllerWithUserBase
{
    /// <summary>
    ///     Renames the current user. Needs the current password.
    /// </summary>
    [HttpPut("UserName")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> ChangeUserName([FromBody] ChangeUserNameRequest request, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        var user   = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        var check = await passwords.Check(db,
                                          user,
                                          user.UserName,
                                          request.Password,
                                          true,
                                          cancellationToken);

        if (check.Status is PasswordCheckStatus.LockedOut)
            return LockedOut(check.RetryAfter);

        if (check.Status is not PasswordCheckStatus.Valid)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidPassword, "The password is wrong.");

        var userName           = request.NewUserName.Trim();
        var normalizedUserName = UserDbo.Normalize(userName);
        if (await db.Users.AnyAsync(u => u.Id != userId && u.NormalizedUserName == normalizedUserName, cancellationToken))
            return Error(StatusCodes.Status409Conflict, ErrorCodes.UserNameTaken, "The user name is already taken.");

        user.UserName           = userName;
        user.NormalizedUserName = normalizedUserName;

        // Immediate transaction: the notes that others received from the user get the new name with it
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        PushState       renamed;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            renamed = await sharing.RenameUser(user, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Taken by a concurrent request
            if (!await db.Users.AnyAsync(u => u.Id != userId && u.NormalizedUserName == normalizedUserName, cancellationToken))
                throw;

            return Error(StatusCodes.Status409Conflict, ErrorCodes.UserNameTaken, "The user name is already taken.");
        }

        // The user name is part of the cached sessions
        sessions.InvalidateCache();
        linkedNotes.NotifyOthers(renamed);

        logger.LogInformation("User {UserId} changed their user name.", userId);

        return NoContent();
    }

    /// <summary>
    ///     Changes the current user's password and revokes every other session, connected AI apps included, except this session's children.
    /// </summary>
    [HttpPut("Password")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var userId    = UserId;
        var sessionId = SessionId;
        var user      = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        var check = await passwords.Check(db,
                                          user,
                                          user.UserName,
                                          request.CurrentPassword,
                                          true,
                                          cancellationToken);

        if (check.Status is PasswordCheckStatus.LockedOut)
            return LockedOut(check.RetryAfter);

        if (check.Status is not PasswordCheckStatus.Valid)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidPassword, "The current password is wrong.");

        user.PasswordHash      = passwords.Hash(user, request.NewPassword);
        user.PasswordChangedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        var revoked = await sessions.RevokeAll(userId, sessionId, cancellationToken);

        logger.LogInformation("User {UserId} changed their password. Revoked {Count} other sessions.", userId, revoked);

        return NoContent();
    }

    /// <summary>
    ///     Lists the current user's unexpired sessions, most recently used first, with those of devices waiting to be erased. Connected AI apps have their own list.
    /// </summary>
    [HttpGet("Sessions")]
    [ProducesResponseType<SessionData[]>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Sessions(CancellationToken cancellationToken = default)
    {
        var userId    = UserId;
        var sessionId = SessionId;
        var now       = time.GetUtcNow().UtcDateTime;

        var result = await db.Sessions
                             .Where(s => s.UserId == userId && s.ExpiresAt > now && s.Kind != SessionKind.Connector)
                             .OrderByDescending(s => s.LastSeenAt)
                             .ThenByDescending(s => s.Id)
                             .Select(s => new SessionData
                              {
                                  Id               = s.Id,
                                  Kind             = s.Kind,
                                  DeviceName       = s.DeviceName,
                                  UserAgent        = s.UserAgent,
                                  IpAddress        = s.IpAddress,
                                  CreatedAt        = s.CreatedAt,
                                  LastSeenAt       = s.LastSeenAt,
                                  ExpiresAt        = s.ExpiresAt,
                                  IsCurrent        = s.Id == sessionId,
                                  ParentSessionId  = s.ParentSessionId,
                                  EraseRequestedAt = s.EraseRequestedAt
                              })
                             .ToArrayAsync(cancellationToken);

        return Ok(result);
    }

    /// <summary>
    ///     Revokes one of the current user's sessions and its children. Revoking the current session also clears the cookie.
    /// </summary>
    /// <param name="id">The session's id.</param>
    /// <param name="erase">
    ///     Also deletes the notes stored on the device, the next time it is online: until then its session stays in the list. For the web and app sessions of other
    ///     devices. Revoking such a session without this ends the wait.
    /// </param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [HttpDelete("Sessions/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> RevokeSession(uint id, [FromQuery] bool erase = false, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        if (erase)
        {
            // A logout deletes the notes of this device by itself
            if (id == SessionId)
                return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "The current session can't be erased.");

            if (!await sessions.RequestErase(userId, id, cancellationToken))
                return Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The session doesn't exist.");

            logger.LogInformation("User {UserId} asked to erase the device of session {SessionId}.", userId, id);

            return NoContent();
        }

        if (await sessions.Revoke(s => s.Id == id && s.UserId == userId, cancellationToken) == 0)
            return Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The session doesn't exist.");

        if (id == SessionId)
            sessions.DeleteCookie(Response);

        logger.LogInformation("User {UserId} revoked session {SessionId}.", userId, id);

        return NoContent();
    }

    /// <summary>
    ///     Revokes every session of the current user, including this one and the connected AI apps, and clears the cookie.
    /// </summary>
    [HttpPost("LogoutEverywhere")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutEverywhere(CancellationToken cancellationToken = default)
    {
        var userId  = UserId;
        var revoked = await sessions.RevokeAll(userId, null, cancellationToken);
        sessions.DeleteCookie(Response);

        logger.LogInformation("User {UserId} logged out everywhere. Revoked {Count} sessions.", userId, revoked);

        return NoContent();
    }

    /// <summary>
    ///     Marks notices of the sync pull as read, for all devices. Those that are newer than the asking device stay unread for the others, and the client only marks them on
    ///     its own.
    /// </summary>
    [HttpPost("Notices/Read")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> NoticesRead([FromBody] NoticesReadRequest request, CancellationToken cancellationToken = default)
    {
        await notices.MarkAsRead(UserId, SessionId, request.Ids, cancellationToken);
        return NoContent();
    }

    /// <summary>
    ///     Dismisses a notice of the sync pull, which removes it for all devices. For a new login or AI app that means "it was me". Asked from a device that is newer than the notice,
    ///     it stays for the others, and the client only hides it on its own.
    /// </summary>
    [HttpPost("Notices/{id}/Seen")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> NoticeSeen(uint id, CancellationToken cancellationToken = default)
        => await notices.Answer(UserId, SessionId, id, NoticeAnswer.Seen, cancellationToken)
               ? NoContent()
               : Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The notice doesn't exist.");

    /// <summary>
    ///     Answers a new login's notice with "it wasn't me": logs the device out, with everything that it added and shared, and brings the notice back if it logs in again.
    /// </summary>
    [HttpPost("Notices/{id}/LogOut")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> NoticeLogOut(uint id, CancellationToken cancellationToken = default)
        => await notices.Answer(UserId, SessionId, id, NoticeAnswer.LogOut, cancellationToken)
               ? NoContent()
               : Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The notice doesn't exist.");

    /// <summary>
    ///     Answers a new AI app's notice with "it wasn't me": disconnects the app, if it still is connected. The device that connected it stays logged in.
    /// </summary>
    [HttpPost("Notices/{id}/Disconnect")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> NoticeDisconnect(uint id, CancellationToken cancellationToken = default)
        => await notices.Answer(UserId, SessionId, id, NoticeAnswer.Disconnect, cancellationToken)
               ? NoContent()
               : Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The notice doesn't exist.");

    /// <summary>
    ///     Creates the widget's read-only device session as a child of the current app session. Replaces the previous device sessions of this app session.
    /// </summary>
    [HttpPost("DeviceSession")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<DeviceSessionCreateResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> CreateDeviceSession([FromBody] DeviceSessionCreateRequest request, CancellationToken cancellationToken = default)
    {
        if (SessionKind is not SessionKind.App)
            return Error(StatusCodes.Status403Forbidden, ErrorCodes.AppSessionRequired, "Device sessions can only be created from the app.");

        var userId    = UserId;
        var sessionId = SessionId;
        await sessions.Revoke(s => s.ParentSessionId == sessionId, cancellationToken);

        var session = await sessions.CreateDevice(userId,
                                                  sessionId,
                                                  request.DeviceName,
                                                  Request.Headers.UserAgent.ToString(),
                                                  HttpContext.GetClientIpAddress(),
                                                  cancellationToken);

        logger.LogInformation("User {UserId} created device session {DeviceSessionId} under session {SessionId}.", userId, session.SessionId, sessionId);

        return Ok(new DeviceSessionCreateResponse
        {
            SessionId = session.SessionId,
            Token     = session.Token,
            ExpiresAt = session.ExpiresAt
        });
    }
}