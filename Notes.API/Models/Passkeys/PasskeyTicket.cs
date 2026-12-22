using Notes.API.Models.Passkeys.Enums;

namespace Notes.API.Models.Passkeys;

/// <summary>
///     One request for a passkey, kept in memory until its answer was used. A refused answer doesn't use it up, so the login page can send the same answer again with
///     the two-factor code.
/// </summary>
public sealed class PasskeyTicket
{
    public required PasskeyPurpose Purpose { get; init; }

    /// <summary>
    ///     The session that asked. Null at login.
    /// </summary>
    public required uint? SessionId { get; init; }

    /// <summary>
    ///     The challenge and the user, as .NET's passkey handler wrote them.
    /// </summary>
    public required string State { get; init; }

    public required DateTime ExpiresAt { get; init; }

    private int _taken;

    /// <summary>
    ///     True for the first caller only.
    /// </summary>
    public bool TryTake()
        => Interlocked.Exchange(ref _taken, 1) == 0;
}