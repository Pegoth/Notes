using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Auth;
using Notes.API.Models.Auth.Enums;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Services;

/// <summary>
///     Hashes and checks passwords. Every check goes through the lockout of <see cref="LoginThrottleService" />.
/// </summary>
public class PasswordService
{
    private static readonly UserDbo DummyUser = new()
    {
        UserName           = "",
        NormalizedUserName = "",
        PasswordHash       = ""
    };

    private readonly string                   _dummyHash;
    private readonly IPasswordHasher<UserDbo> _hasher;
    private readonly LoginThrottleService     _throttle;

    public PasswordService(IPasswordHasher<UserDbo> hasher, LoginThrottleService throttle)
    {
        _hasher   = hasher;
        _throttle = throttle;

        // Unknown users are checked against this, so the response time doesn't reveal which names exist
        _dummyHash = hasher.HashPassword(DummyUser, Guid.NewGuid().ToString());
    }

    public string Hash(UserDbo user, string password)
        => _hasher.HashPassword(user, password);

    /// <summary>
    ///     Checks the password of <paramref name="user" />, or of an unknown user when it is null. Rehashes the stored hash when the hasher asks for it.
    /// </summary>
    /// <param name="db">Used to store a rehashed password.</param>
    /// <param name="user">The user, or null when the user name doesn't exist.</param>
    /// <param name="userName">The user name that was entered. The lockout is counted on its normalized form.</param>
    /// <param name="password">The password that was entered.</param>
    /// <param name="isTrusted">True for a session or a known device of the user, whose failures are counted apart from those of strangers.</param>
    /// <param name="cancellationToken">Cancels the rehash.</param>
    public async Task<PasswordCheckResult> Check
    (
        NotesDbContext    db,
        UserDbo?          user,
        string            userName,
        string            password,
        bool              isTrusted,
        CancellationToken cancellationToken
    )
    {
        var key = isTrusted && user is not null
                      ? $"trusted-login:{user.Id}"
                      : UserDbo.Normalize(userName);

        if (!_throttle.TryStart(key, out var retryAfter))
            return new(PasswordCheckStatus.LockedOut, retryAfter);

        if (user is null)
        {
            // Take as long as a real check
            _hasher.VerifyHashedPassword(DummyUser, _dummyHash, password);
            return new(PasswordCheckStatus.Invalid);
        }

        var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result is PasswordVerificationResult.Failed)
            return new(PasswordCheckStatus.Invalid);

        _throttle.Reset(key);

        if (result is PasswordVerificationResult.SuccessRehashNeeded)
        {
            var hash = _hasher.HashPassword(user, password);
            await db.Users
                    .Where(u => u.Id == user.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, hash), cancellationToken);
        }

        return new(PasswordCheckStatus.Valid);
    }
}