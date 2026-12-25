using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

public class SessionDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    public uint UserId { get; set; }

    /// <summary>
    ///     The session that created this one (the app session of a widget device session). Revoked together with it.
    /// </summary>
    public uint? ParentSessionId { get; set; }

    public SessionKind Kind { get; set; }

    /// <summary>
    ///     SHA-256 hash of the token. The token itself is never stored.
    /// </summary>
    [MaxLength(32)]
    public required byte[] TokenHash { get; set; }

    [MaxLength(100)]
    public string? DeviceName { get; set; }

    [MaxLength(512)]
    public string? UserAgent { get; set; }

    [MaxLength(64)]
    public string? IpAddress { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime LastSeenAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? ReauthenticatedAt { get; set; }

    /// <summary>
    ///     When the user first logged in on this session's device, as far as its cookie tells. Null for sessions from before login notices, which count as older.
    ///     The device's <see cref="NoticeDbo" /> has the same time. For a <see cref="SessionKind.Connector" /> session the <see cref="GetDeviceTime" /> of the device
    ///     that connected the AI app, so it goes when the user says that the device isn't theirs, or lost it. Null when it was connected before that was stored.
    /// </summary>
    public DateTime? DeviceKnownSince { get; set; }

    /// <summary>
    ///     Set while the device is waiting to be erased: the session no longer works, it only tells the device to delete its notes. The widget session of an app
    ///     session waits with it.
    /// </summary>
    public DateTime? EraseRequestedAt { get; set; }

    public virtual UserDbo? User { get; set; }

    public virtual SessionDbo? ParentSession { get; set; }

    public virtual ICollection<SessionDbo> ChildSessions { get; set; } = [];

    /// <summary>
    ///     Only for <see cref="SessionKind.Connector" /> sessions.
    /// </summary>
    public virtual ConnectionDbo? Connection { get; set; }

    /// <summary>
    ///     The time that stands for the session's device, in its notices, passkeys and AI apps: when the user first logged in on it. A device that has no such time (from before
    ///     login notices, so its cookie has none) can't be told from others like it, so there it is the session's own.
    /// </summary>
    public static DateTime GetDeviceTime(DateTime? deviceKnownSince, DateTime createdAt)
        => deviceKnownSince is {} knownSince && knownSince > DateTime.MinValue
               ? knownSince
               : createdAt;
}