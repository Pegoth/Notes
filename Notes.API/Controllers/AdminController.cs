using System.Linq.Expressions;
using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notes.API.Authentication;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Requests.Admin;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Admin.Sub;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Controllers;

/// <summary>
///     User management. Needs an admin session that was reauthenticated recently, otherwise 403 <c>ReauthenticationRequired</c>.
///     Admins can't change themselves here (400 <c>Self</c>): Settings does that, where it needs the current password.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = SessionPolicies.Admin)]
[ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
public class AdminController
(
    NotesDbContext           db,
    ISessionService          sessions,
    PasswordService          passwords,
    PasswordResetService     passwordReset,
    TwoFactorService         twoFactor,
    SharingService           sharing,
    LinkedNotesService       linkedNotes,
    TimeProvider             time,
    ILogger<AdminController> logger
) : ControllerWithUserBase
{
    /// <summary>
    ///     Lists every user, alphabetically.
    /// </summary>
    [HttpGet("Users")]
    [ProducesResponseType<AdminUserData[]>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Users(CancellationToken cancellationToken = default)
    {
        var users = await db.Users
                            .OrderBy(u => u.NormalizedUserName)
                            .Select(GetUserMap())
                            .ToArrayAsync(cancellationToken);

        return Ok(users);
    }

    /// <summary>
    ///     Creates a user.
    /// </summary>
    [HttpPost("Users")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<AdminUserData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> CreateUser([FromBody] AdminUserCreateRequest request, CancellationToken cancellationToken = default)
    {
        var userName           = request.UserName.Trim();
        var normalizedUserName = UserDbo.Normalize(userName);
        if (await db.Users.AnyAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken))
            return UserNameTaken();

        var user = new UserDbo
        {
            UserName           = userName,
            NormalizedUserName = normalizedUserName,
            PasswordHash       = "",
            IsAdmin            = request.IsAdmin,
            CreatedAt          = time.GetUtcNow().UtcDateTime
        };

        user.PasswordHash = passwords.Hash(user, request.Password);
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Taken by a concurrent request
            db.ChangeTracker.Clear();
            if (!await db.Users.AnyAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken))
                throw;

            return UserNameTaken();
        }

        logger.LogInformation("Admin {AdminId} created user {UserId} (admin: {IsAdmin}).", UserId, user.Id, user.IsAdmin);

        return Ok(new AdminUserData
        {
            Id               = user.Id,
            UserName         = user.UserName,
            IsAdmin          = user.IsAdmin,
            TwoFactorEnabled = false,
            CreatedAt        = user.CreatedAt,
            LastSeenAt       = null,
            NoteCount        = 0
        });
    }

    /// <summary>
    ///     Renames a user or changes their admin flag. The last admin can't be demoted.
    /// </summary>
    [HttpPatch("Users/{id}")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> UpdateUser(uint id, [FromBody] AdminUserUpdateRequest request, CancellationToken cancellationToken = default)
    {
        // Immediate transaction, so two admins can't demote each other at the same time
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return UserNotFound();

        if (request.IsAdmin is false && user.IsAdmin)
        {
            if (await CheckAdminRemoval(user, cancellationToken) is {} error)
                return error;

            user.IsAdmin = false;
        }
        else if (request.IsAdmin is true)
            user.IsAdmin = true;

        if (id == UserId)
            return SelfError();

        if (request.UserName is not null)
        {
            var userName           = request.UserName.Trim();
            var normalizedUserName = UserDbo.Normalize(userName);
            if (await db.Users.AnyAsync(u => u.Id != id && u.NormalizedUserName == normalizedUserName, cancellationToken))
                return UserNameTaken();

            user.UserName           = userName;
            user.NormalizedUserName = normalizedUserName;
        }

        await db.SaveChangesAsync(cancellationToken);

        // The notes that others received from the user show the name
        var renamed = request.UserName is null
                          ? null
                          : await sharing.RenameUser(user, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        // The user name and admin flag are part of the cached sessions
        sessions.InvalidateCache();
        if (renamed is not null)
            linkedNotes.NotifyOthers(renamed);

        logger.LogInformation("Admin {AdminId} updated user {UserId} (admin: {IsAdmin}).", UserId, id, user.IsAdmin);

        return NoContent();
    }

    /// <summary>
    ///     Sets a user's password and revokes all of their sessions.
    /// </summary>
    [HttpPut("Users/{id}/Password")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> ResetPassword(uint id, [FromBody] AdminPasswordResetRequest request, CancellationToken cancellationToken = default)
    {
        if (id == UserId)
            return SelfError();

        var user = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return UserNotFound();

        var revoked = await passwordReset.Reset(user, request.NewPassword, cancellationToken);

        logger.LogInformation("Admin {AdminId} reset the password of user {UserId}. Revoked {Count} sessions.", UserId, id, revoked);

        return NoContent();
    }

    /// <summary>
    ///     Turns off a user's two-factor authentication, for someone who lost their authenticator app and recovery codes. Their sessions stay.
    ///     Admins turn off their own in Settings, where it needs a code.
    /// </summary>
    [HttpDelete("Users/{id}/TwoFactor")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> TurnOffTwoFactor(uint id, CancellationToken cancellationToken = default)
    {
        if (id == UserId)
            return SelfError();

        if (!await db.Users.AnyAsync(u => u.Id == id, cancellationToken))
            return UserNotFound();

        if (await twoFactor.Disable(id, cancellationToken))
            logger.LogInformation("Admin {AdminId} turned off the two-factor authentication of user {UserId}.", UserId, id);

        return NoContent();
    }

    /// <summary>
    ///     Deletes a user with all of their sessions, groups and notes. Whoever received a note from them keeps it. The last admin can't be deleted.
    /// </summary>
    [HttpDelete("Users/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> DeleteUser(uint id, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
            return UserNotFound();

        if (user.IsAdmin && await CheckAdminRemoval(user, cancellationToken) is {} error)
            return error;

        if (id == UserId)
            return SelfError();

        // First, because the notes of the others must not lose their sharing without a word
        var removed = await sharing.RemoveUser(user, cancellationToken);
        await db.Users.Where(u => u.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        sessions.InvalidateCache();
        linkedNotes.NotifyOthers(removed);

        logger.LogInformation("Admin {AdminId} deleted user {UserId}.", UserId, id);

        return NoContent();
    }

    #region Helpers
    private static Expression<Func<UserDbo, AdminUserData>> GetUserMap()
        => u => new()
        {
            Id               = u.Id,
            UserName         = u.UserName,
            IsAdmin          = u.IsAdmin,
            TwoFactorEnabled = u.TwoFactor != null,
            CreatedAt        = u.CreatedAt,
            LastSeenAt = u.Sessions
                          .OrderByDescending(s => s.LastSeenAt)
                          .Select(s => (DateTime?) s.LastSeenAt)
                          .FirstOrDefault(),
            NoteCount = u.Notes.Count(n => n.DeletedAt == null)
        };

    /// <summary>
    ///     The error when the admin <paramref name="target" /> must stay an admin, or null when it can be demoted or deleted.
    /// </summary>
    private async Task<IActionResult?> CheckAdminRemoval(UserDbo target, CancellationToken cancellationToken)
    {
        if (!await db.Users.AnyAsync(u => u.IsAdmin && u.Id != target.Id, cancellationToken))
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.LastAdmin, "There must be at least one admin.");

        return target.Id == UserId
                   ? SelfError()
                   : null;
    }

    private ObjectResult SelfError()
        => Error(StatusCodes.Status400BadRequest, ErrorCodes.Self, "You can't change yourself here. Use Settings instead.");

    private ObjectResult UserNotFound()
        => Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The user doesn't exist.");

    private ObjectResult UserNameTaken()
        => Error(StatusCodes.Status409Conflict, ErrorCodes.UserNameTaken, "The user name is already taken.");
    #endregion
}