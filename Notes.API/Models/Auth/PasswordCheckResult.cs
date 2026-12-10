using Notes.API.Models.Auth.Enums;

namespace Notes.API.Models.Auth;

/// <param name="Status">The outcome of the check.</param>
/// <param name="RetryAfter">How long the user name stays locked out. Only set for <see cref="PasswordCheckStatus.LockedOut" />.</param>
public readonly record struct PasswordCheckResult(PasswordCheckStatus Status, TimeSpan RetryAfter = default);