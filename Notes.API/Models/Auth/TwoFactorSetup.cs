namespace Notes.API.Models.Auth;

/// <summary>
///     A started two-factor setup, kept in memory until the first valid code turns it on.
/// </summary>
public sealed class TwoFactorSetup
{
    public required byte[] Secret { get; init; }

    public required DateTime ExpiresAt { get; init; }
}