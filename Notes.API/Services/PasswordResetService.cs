using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Notes.API.Interfaces;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Constants;
using Notes.Persistence.Models;

namespace Notes.API.Services;

/// <summary>
///     Sets the password of a user who can't: by an admin, or at startup with <c>RESET_PASSWORD</c>.
/// </summary>
public class PasswordResetService
(
    NotesDbContext                db,
    PasswordService               passwords,
    IPasswordHasher<UserDbo>      hasher,
    ISessionService               sessions,
    TimeProvider                  time,
    ILogger<PasswordResetService> logger
)
{
    /// <summary>
    ///     Sets the password, ends all of the user's sessions and deletes their passkeys, so nobody else can still log in. Two-factor authentication stays as it is.
    /// </summary>
    /// <param name="user">The user, tracked.</param>
    /// <param name="newPassword">The new password, already checked.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    /// <returns>The number of sessions ended.</returns>
    public async Task<int> Reset(UserDbo user, string newPassword, CancellationToken cancellationToken)
    {
        user.PasswordHash      = passwords.Hash(user, newPassword);
        user.PasswordChangedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        // The sessions first: one of them could add another passkey otherwise
        var ended = await sessions.RevokeAll(user.Id, null, cancellationToken);
        await db.DeletePasskeys(user.Id, null, cancellationToken);

        return ended;
    }

    /// <summary>
    ///     Resets the password of the user named in <c>RESET_PASSWORD</c> to <c>DEFAULT_PASS</c>. The same user and password are reset only once,
    ///     so a variable that was left there doesn't undo a later change of the password at the next start. A start without it forgets that.
    /// </summary>
    /// <param name="userName">The value of <c>RESET_PASSWORD</c>.</param>
    /// <param name="newPassword">The value of <c>DEFAULT_PASS</c>.</param>
    /// <param name="cancellationToken">Cancels the database access.</param>
    public async Task ResetAtStartup(string? userName, string? newPassword, CancellationToken cancellationToken = default)
    {
        var applied = await db.GetStateValue<string>(StateKeys.PasswordReset, null, cancellationToken);
        if (string.IsNullOrWhiteSpace(userName))
        {
            if (applied is null)
                return;

            await db.SetStateValue<string>(StateKeys.PasswordReset, null, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var normalizedUserName = UserDbo.Normalize(userName);
        var user               = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken);
        if (user is null)
        {
            // The value isn't logged: it may be a password entered in the wrong place
            logger.LogWarning("RESET_PASSWORD did nothing: it must be the name of an existing user.");
            return;
        }

        if (string.IsNullOrEmpty(newPassword) || !new NewPasswordAttribute().IsValid(newPassword))
        {
            logger.LogWarning("RESET_PASSWORD did nothing: DEFAULT_PASS, the new password of {UserName}, must be {MinLength} to {MaxLength} characters long.",
                              user.UserName,
                              NewPasswordAttribute.MinLength,
                              NewPasswordAttribute.MaxLength);

            return;
        }

        var prefix = $"{user.Id}:";
        if (applied?.StartsWith(prefix, StringComparison.Ordinal) is true
         && hasher.VerifyHashedPassword(user, applied[prefix.Length..], newPassword) is not PasswordVerificationResult.Failed)
        {
            logger.LogWarning("RESET_PASSWORD did nothing: the password of {UserName} was already reset. Remove the variable.", user.UserName);
            return;
        }

        var ended = await Reset(user, newPassword, cancellationToken);

        // Last, so a start that fails before this does it again. Hashed, because it is a password
        await db.SetStateValue(StateKeys.PasswordReset, prefix + hasher.HashPassword(user, newPassword), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogWarning("Reset the password of {UserName} to DEFAULT_PASS and ended {Count} sessions. Log in, change the password, and remove RESET_PASSWORD.", user.UserName, ended);
    }
}