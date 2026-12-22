using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Auth;

/// <summary>
///     A validated session and its user, as cached by the session service.
/// </summary>
public sealed record SessionInfo
{
    public required uint SessionId { get; init; }

    public required uint UserId { get; init; }

    public required string UserName { get; init; }

    public required bool IsAdmin { get; init; }

    public required SessionKind Kind { get; init; }

    public required DateTime LastSeenAt { get; init; }

    public required DateTime ExpiresAt { get; init; }

    public DateTime? ReauthenticatedAt { get; init; }

    /// <summary>
    ///     When the user first logged in on the device. Null for sessions from before login notices.
    /// </summary>
    public DateTime? DeviceKnownSince { get; init; }

    /// <summary>
    ///     The cache generation this entry was read in. Entries from an older generation are read again.
    /// </summary>
    public long Generation { get; init; }
}