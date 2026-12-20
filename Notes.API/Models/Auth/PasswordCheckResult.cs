using Notes.API.Models.Auth.Enums;

namespace Notes.API.Models.Auth;

/// <summary>
///     The outcome of checking a password or a two-factor code.
/// </summary>
/// <param name="Status">The outcome of the check.</param>
/// <param name="RetryAfter">How long the lockout lasts. Only set for <see cref="PasswordCheckStatus.LockedOut" />.</param>
public readonly record struct PasswordCheckResult(PasswordCheckStatus Status, TimeSpan RetryAfter = default);