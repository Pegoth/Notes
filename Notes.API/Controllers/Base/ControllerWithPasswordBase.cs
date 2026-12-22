using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Auth.Enums;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Controllers.Base;

/// <summary>
///     Checks the password and the two-factor code of the current user, for what a session alone may not do.
/// </summary>
public abstract class ControllerWithPasswordBase(NotesDbContext db, PasswordService passwords, TwoFactorService twoFactor) : ControllerWithUserBase
{
    protected NotesDbContext DB => db;

    protected PasswordService Passwords => passwords;

    protected TwoFactorService TwoFactor => twoFactor;

    /// <summary>
    ///     The current user, or null when they were deleted during the request.
    /// </summary>
    protected Task<UserDbo?> GetUser(CancellationToken cancellationToken)
    {
        var userId = UserId;
        return db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
    }

    /// <summary>
    ///     The error when the password is wrong, or while two-factor authentication is on the code, otherwise null.
    /// </summary>
    protected async Task<IActionResult?> Confirm(UserDbo user, string password, string? code, CancellationToken cancellationToken)
    {
        if (await CheckPassword(user, password, cancellationToken) is {} error)
            return error;

        // Last, because checking a code uses it up
        return await twoFactor.IsEnabled(user.Id, cancellationToken)
                   ? await CheckCode(user.Id, code, true, cancellationToken)
                   : null;
    }

    /// <summary>
    ///     The error for a wrong password of the current user, or null when it was right.
    /// </summary>
    protected async Task<IActionResult?> CheckPassword(UserDbo user, string password, CancellationToken cancellationToken)
    {
        var check = await passwords.Check(db,
                                          user,
                                          user.UserName,
                                          password,
                                          true,
                                          cancellationToken);

        return check.Status switch
        {
            PasswordCheckStatus.Valid     => null,
            PasswordCheckStatus.LockedOut => LockedOut(check.RetryAfter),
            _                             => Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidPassword, "The password is wrong.")
        };
    }

    /// <summary>
    ///     The error for a missing or wrong two-factor code, or null when it was right.
    /// </summary>
    protected async Task<IActionResult?> CheckCode(uint userId, string? code, bool isTrusted, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(code)
               ? Error(StatusCodes.Status403Forbidden, ErrorCodes.TwoFactorRequired, "A two-factor code is required.")
               : CodeError(await twoFactor.Check(userId, code, isTrusted, cancellationToken));
}