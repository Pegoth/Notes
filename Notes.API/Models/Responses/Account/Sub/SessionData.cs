using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Account.Sub;

public class SessionData
{
    public required uint Id { get; set; }

    public required SessionKind Kind { get; set; }

    public string? DeviceName { get; set; }

    public string? UserAgent { get; set; }

    public string? IpAddress { get; set; }

    public required DateTime CreatedAt { get; set; }

    public required DateTime LastSeenAt { get; set; }

    public required DateTime ExpiresAt { get; set; }

    /// <summary>
    ///     True for the session making the request.
    /// </summary>
    public required bool IsCurrent { get; set; }

    /// <summary>
    ///     The app session that created this device session.
    /// </summary>
    public uint? ParentSessionId { get; set; }

    /// <summary>
    ///     Set while the device is waiting to be erased. It is logged out already.
    /// </summary>
    public DateTime? EraseRequestedAt { get; set; }
}