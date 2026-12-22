using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Services;

/// <summary>
///     Lets .NET's passkey handler find users and their passkeys. It only reads: <see cref="PasskeyService" /> writes them, and Notes uses nothing else of ASP.NET's
///     user system.
/// </summary>
public sealed class PasskeyStore(NotesDbContext db) : IUserPasskeyStore<UserDbo>
{
    // Stored in every passkey, so it can't change
    private const string HandlePrefix = "notes-user-";

    public void Dispose()
    {
    }

    /// <summary>
    ///     The id of the user inside a passkey, which tells who logs in when no user name was typed.
    /// </summary>
    public static string GetHandle(uint userId)
        => HandlePrefix + userId.ToString(CultureInfo.InvariantCulture);

    public async Task<UserDbo?> FindByIdAsync(string userId, CancellationToken cancellationToken)
        => userId.StartsWith(HandlePrefix, StringComparison.Ordinal)
        && uint.TryParse(userId[HandlePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
               ? await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
               : null;

    public Task<UserDbo?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken)
        => db.Passkeys.Where(p => p.CredentialId == credentialId).Select(p => p.User).FirstOrDefaultAsync(cancellationToken);

    public async Task<UserPasskeyInfo?> FindPasskeyAsync(UserDbo user, byte[] credentialId, CancellationToken cancellationToken)
        => await db.Passkeys.FirstOrDefaultAsync(p => p.UserId == user.Id && p.CredentialId == credentialId, cancellationToken) is {} passkey
               ? ToInfo(passkey)
               : null;

    public async Task<IList<UserPasskeyInfo>> GetPasskeysAsync(UserDbo user, CancellationToken cancellationToken)
        => (await db.Passkeys.Where(p => p.UserId == user.Id).ToListAsync(cancellationToken)).Select(ToInfo).ToList();

    public Task<string> GetUserIdAsync(UserDbo user, CancellationToken cancellationToken)
        => Task.FromResult(GetHandle(user.Id));

    public Task<string?> GetUserNameAsync(UserDbo user, CancellationToken cancellationToken)
        => Task.FromResult<string?>(user.UserName);

    public Task<string?> GetNormalizedUserNameAsync(UserDbo user, CancellationToken cancellationToken)
        => Task.FromResult<string?>(user.NormalizedUserName);

    /// <summary>
    ///     What isn't stored is only true or empty here, and the handler doesn't read it.
    /// </summary>
    private static UserPasskeyInfo ToInfo(PasskeyDbo passkey)
        => new(passkey.CredentialId,
               passkey.PublicKey,
               passkey.CreatedAt,
               passkey.SignCount,
               passkey.Transports.ToArray(),
               true,
               passkey.IsBackupEligible,
               false,
               [],
               []);

    #region Not used
    public Task AddOrUpdatePasskeyAsync(UserDbo user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task RemovePasskeyAsync(UserDbo user, byte[] credentialId, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<UserDbo?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task SetUserNameAsync(UserDbo user, string? userName, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task SetNormalizedUserNameAsync(UserDbo user, string? normalizedName, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<IdentityResult> CreateAsync(UserDbo user, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<IdentityResult> UpdateAsync(UserDbo user, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<IdentityResult> DeleteAsync(UserDbo user, CancellationToken cancellationToken)
        => throw new NotSupportedException();
    #endregion
}