using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     Something that the user should see, until it is dismissed on one of their devices.
/// </summary>
public class NoticeData
{
    public required uint Id { get; set; }

    public required NoticeKind Kind { get; set; }

    public string? DeviceName { get; set; }

    public string? UserAgent { get; set; }

    public string? IpAddress { get; set; }

    /// <summary>
    ///     The name that a new AI app or access token was given.
    /// </summary>
    public string? ConnectionName { get; set; }

    /// <summary>
    ///     When it happened: for a new login the device's latest one.
    /// </summary>
    public required DateTime At { get; set; }

    /// <summary>
    ///     Whether it was marked as read on one of the user's devices.
    /// </summary>
    public required bool Read { get; set; }

    /// <summary>
    ///     The invitation or the ended sharing that the buttons are for.
    /// </summary>
    public uint? ShareId { get; set; }

    /// <summary>
    ///     The user's own note that it is about. Null for an invitation.
    /// </summary>
    public Guid? NoteId { get; set; }

    /// <summary>
    ///     The other user, for notices about shared notes.
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    ///     The title of the shared note at that time.
    /// </summary>
    public string? NoteTitle { get; set; }

    /// <summary>
    ///     What an invitation allows.
    /// </summary>
    public bool? CanEdit { get; set; }

    /// <summary>
    ///     Until when an invitation can be accepted. Null without an end.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>
    ///     Why a sharing ended.
    /// </summary>
    public ShareEndReason? EndReason { get; set; }
}