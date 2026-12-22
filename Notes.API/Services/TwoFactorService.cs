using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Notes.API.Models.Auth;
using Notes.API.Models.Auth.Enums;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Services;

/// <summary>
///     Two-factor authentication: turning it on and off, and checking codes. Every check goes through the lockout of <see cref="LoginThrottleService" />.
/// </summary>
public class TwoFactorService(NotesDbContext db, LoginThrottleService throttle, IMemoryCache cache, TimeProvider time)
{
    public const int RecoveryCodeCount = 10;

    // 80 random bits, too many to find from the stored hash, and 16 characters in base32
    private const int RecoveryCodeBytes  = 10;
    private const int RecoveryCodeLength = 16;

    private static readonly TimeSpan SetupLifetime = TimeSpan.FromMinutes(30);

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    public Task<bool> IsEnabled(uint userId, CancellationToken cancellationToken)
        => db.TwoFactors.AnyAsync(t => t.UserId == userId, cancellationToken);

    /// <summary>
    ///     Whether a login with a passkey needs a code too, which it does unless the user turned that off. Null while two-factor authentication is off.
    /// </summary>
    public Task<bool?> AsksAfterPasskey(uint userId, CancellationToken cancellationToken)
        => db.TwoFactors.Where(t => t.UserId == userId).Select(t => (bool?) !t.PasskeysSkipCode).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    ///     Sets <see cref="AsksAfterPasskey" />. False when two-factor authentication is off.
    /// </summary>
    public async Task<bool> SetAskAfterPasskey(uint userId, bool ask, CancellationToken cancellationToken)
        => await db.TwoFactors.Where(t => t.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(t => t.PasskeysSkipCode, !ask), cancellationToken) > 0;

    #region Turning on and off
    /// <summary>
    ///     Starts a setup with a new secret, in place of the session's earlier one. The database changes only in <see cref="Enable" />.
    /// </summary>
    public byte[] StartSetup(uint userId, uint sessionId)
    {
        var secret = RandomNumberGenerator.GetBytes(Totp.SecretBytes);
        cache.Set(GetSetupKey(userId, sessionId),
                  new TwoFactorSetup
                  {
                      Secret    = secret,
                      ExpiresAt = UtcNow + SetupLifetime
                  },
                  SetupLifetime);

        return secret;
    }

    /// <summary>
    ///     The setup started in this session, or null when there is none or it is too old.
    /// </summary>
    public TwoFactorSetup? GetSetup(uint userId, uint sessionId)
        => cache.TryGetValue(GetSetupKey(userId, sessionId), out TwoFactorSetup? setup) && setup?.ExpiresAt > UtcNow
               ? setup
               : null;

    /// <summary>
    ///     Checks the first code of a setup.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="setup">The started setup.</param>
    /// <param name="code">The code that was entered.</param>
    /// <param name="step">The time step of a valid code, for <see cref="Enable" />.</param>
    public PasswordCheckResult CheckSetup(uint userId, TwoFactorSetup setup, string code, out long step)
    {
        step = 0;

        var key = GetThrottleKey(userId, true);
        if (!throttle.TryStart(key, out var retryAfter))
            return new(PasswordCheckStatus.LockedOut, retryAfter);

        if (Totp.FindStep(setup.Secret, Normalize(code), time.GetUtcNow()) is not {} found)
            return new(PasswordCheckStatus.Invalid);

        throttle.Reset(key);
        step = found;
        return new(PasswordCheckStatus.Valid);
    }

    /// <summary>
    ///     Turns two-factor authentication on with the secret of a finished setup.
    /// </summary>
    /// <returns>The recovery codes, or null when it was already on.</returns>
    public async Task<string[]?> Enable(uint userId, uint sessionId, TwoFactorSetup setup, long step, CancellationToken cancellationToken)
    {
        var codes = CreateRecoveryCodes();
        db.TwoFactors.Add(new()
        {
            UserId        = userId,
            Secret        = setup.Secret,
            LastStep      = step,
            EnabledAt     = UtcNow,
            RecoveryCodes = ToRows(userId, codes)
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Turned on by a concurrent request
            db.ChangeTracker.Clear();
            if (!await IsEnabled(userId, cancellationToken))
                throw;

            return null;
        }

        cache.Remove(GetSetupKey(userId, sessionId));
        return codes;
    }

    /// <summary>
    ///     Turns two-factor authentication off and forgets the secret and the recovery codes. False when it was off.
    /// </summary>
    public async Task<bool> Disable(uint userId, CancellationToken cancellationToken)
    {
        var deleted = await db.TwoFactors.Where(t => t.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        throttle.Reset(GetThrottleKey(userId, true));
        throttle.Reset(GetThrottleKey(userId, false));
        return deleted > 0;
    }

    /// <summary>
    ///     Turns two-factor authentication off by user name. False when it was off or there is no such user.
    /// </summary>
    public async Task<bool> Disable(string userName, CancellationToken cancellationToken = default)
    {
        var normalizedUserName = UserDbo.Normalize(userName);
        var user               = await db.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken);
        return user is not null && await Disable(user.Id, cancellationToken);
    }

    /// <summary>
    ///     Replaces the recovery codes, the unused ones too. Null when two-factor authentication is off.
    /// </summary>
    public async Task<string[]?> ReplaceRecoveryCodes(uint userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await IsEnabled(userId, cancellationToken))
            return null;

        await db.RecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);

        var codes = CreateRecoveryCodes();
        db.RecoveryCodes.AddRange(ToRows(userId, codes));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return codes;
    }
    #endregion

    #region Checking codes
    /// <summary>
    ///     Checks a code of the authenticator app, or a recovery code, and uses it up.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="code">The code that was entered.</param>
    /// <param name="isTrusted">True for a session or a known device of the user, whose failures are counted apart from those of strangers.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<PasswordCheckResult> Check(uint userId, string code, bool isTrusted, CancellationToken cancellationToken)
    {
        var key = GetThrottleKey(userId, isTrusted);
        if (!throttle.TryStart(key, out var retryAfter))
            return new(PasswordCheckStatus.LockedOut, retryAfter);

        var normalized = Normalize(code);
        var isValid = normalized.Length switch
        {
            Totp.Digits        => await UseCode(userId, normalized, cancellationToken),
            RecoveryCodeLength => await UseRecoveryCode(userId, normalized, cancellationToken),
            _                  => false
        };

        if (!isValid)
            return new(PasswordCheckStatus.Invalid);

        throttle.Reset(key);
        return new(PasswordCheckStatus.Valid);
    }

    private async Task<bool> UseCode(uint userId, string code, CancellationToken cancellationToken)
    {
        var secret = await db.TwoFactors.Where(t => t.UserId == userId).Select(t => t.Secret).FirstOrDefaultAsync(cancellationToken);
        if (secret is null || Totp.FindStep(secret, code, time.GetUtcNow()) is not {} step)
            return false;

        // The condition lets only one request use a code, also when two arrive at once
        return await db.TwoFactors
                       .Where(t => t.UserId == userId && t.LastStep < step)
                       .ExecuteUpdateAsync(s => s.SetProperty(t => t.LastStep, step), cancellationToken)
             > 0;
    }

    private async Task<bool> UseRecoveryCode(uint userId, string code, CancellationToken cancellationToken)
    {
        var hash = Hash(code);
        return await db.RecoveryCodes.Where(c => c.UserId == userId && c.CodeHash == hash).ExecuteDeleteAsync(cancellationToken) > 0;
    }
    #endregion

    #region Helpers
    /// <summary>
    ///     New recovery codes, in groups of four for reading (ABCD-EFGH-IJKL-MNOP).
    /// </summary>
    private static string[] CreateRecoveryCodes()
        => Enumerable.Range(0, RecoveryCodeCount)
                     .Select(_ => Base32.Encode(RandomNumberGenerator.GetBytes(RecoveryCodeBytes)))
                     .Select(c => string.Join('-', c.Chunk(4).Select(part => new string(part))))
                     .ToArray();

    private static List<RecoveryCodeDbo> ToRows(uint userId, string[] codes)
        => codes.Select(c => new RecoveryCodeDbo
                 {
                     UserId   = userId,
                     CodeHash = Hash(Normalize(c))
                 })
                .ToList();

    private static byte[] Hash(string normalizedCode)
        => SHA256.HashData(Encoding.UTF8.GetBytes(normalizedCode));

    /// <summary>
    ///     The code in upper case, without the spaces and hyphens it may be typed or pasted with.
    /// </summary>
    private static string Normalize(string code)
        => string.Concat(code.Where(c => c != '-' && !char.IsWhiteSpace(c))).ToUpperInvariant();

    private static string GetSetupKey(uint userId, uint sessionId)
        => $"two-factor-setup:{userId}:{sessionId}";

    /// <summary>
    ///     In lower case, so it can't equal a normalized user name.
    /// </summary>
    private static string GetThrottleKey(uint userId, bool isTrusted)
        => isTrusted
               ? $"trusted-two-factor:{userId}"
               : $"two-factor:{userId}";
    #endregion
}