using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     Something about the account or a shared note that the user's devices show until the user answers it. An answered notice is deleted, except a login that wasn't the
///     user's (<see cref="RejectedAt" />).
/// </summary>
public class NoticeDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    public uint UserId { get; set; }

    public NoticeKind Kind { get; set; }

    /// <summary>
    ///     A copy of the session's device name, because the notice stays after the session is gone.
    /// </summary>
    [MaxLength(100)]
    public string? DeviceName { get; set; }

    /// <summary>
    ///     A copy of the session's user agent.
    /// </summary>
    [MaxLength(512)]
    public string? UserAgent { get; set; }

    /// <summary>
    ///     A copy of the session's address.
    /// </summary>
    [MaxLength(64)]
    public string? IpAddress { get; set; }

    /// <summary>
    ///     For a new login the same as the device's <see cref="SessionDbo.DeviceKnownSince" />, which is how the device's later logins find its notice, and
    ///     the notice the device's sessions. For a new passkey or AI app the <see cref="SessionDbo.GetDeviceTime" /> of the device that added it.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    ///     The device's latest login, or when the passkey or the AI app was added. Otherwise <see cref="CreatedAt" />.
    /// </summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     When the user said that the login wasn't theirs. The notice isn't shown then, but comes back when the device logs in again.
    /// </summary>
    public DateTime? RejectedAt { get; set; }

    /// <summary>
    ///     When the user marked it as read on one of their devices. A later login of the device makes it unread again.
    /// </summary>
    public DateTime? ReadAt { get; set; }

    /// <summary>
    ///     The sharing that an invitation or an ended sharing is about, for its buttons. Null for the other kinds.
    /// </summary>
    public uint? ShareId { get; set; }

    /// <summary>
    ///     The user's own note that the notice is about. Null for an invitation, and it isn't a foreign key, because the notice may outlive the note.
    /// </summary>
    public Guid? NoteId { get; set; }

    /// <summary>
    ///     A copy of the other user's name.
    /// </summary>
    [MaxLength(64)]
    public string? UserName { get; set; }

    /// <summary>
    ///     A copy of the shared note's title.
    /// </summary>
    [MaxLength(500)]
    public string? NoteTitle { get; set; }

    /// <summary>
    ///     The session of the AI app or access token that was added. It isn't a foreign key, because the notice stays after the app is disconnected: whoever connected it
    ///     could hide it that way otherwise.
    /// </summary>
    public uint? ConnectionId { get; set; }

    /// <summary>
    ///     A copy of the name that the AI app or access token was given.
    /// </summary>
    [MaxLength(100)]
    public string? ConnectionName { get; set; }

    public virtual UserDbo? User { get; set; }

    public virtual ShareDbo? Share { get; set; }
}