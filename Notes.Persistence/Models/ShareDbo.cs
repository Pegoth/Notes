using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     A note that its owner shares with one other user. The recipient gets a note of their own, and the server keeps the content of both alike.
///     A declined invitation is deleted, and so is the sharing once the recipient deletes or adopts their note.
/// </summary>
public class ShareDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    /// <summary>
    ///     The owner's note. Null once the sharing ended, so nothing can lead from the recipient's note to it.
    /// </summary>
    public Guid? NoteId { get; set; }

    /// <summary>
    ///     Null when the owner's account is gone.
    /// </summary>
    public uint? OwnerId { get; set; }

    /// <summary>
    ///     A copy of the owner's name, for when the account is gone.
    /// </summary>
    [MaxLength(64)]
    public required string OwnerName { get; set; }

    /// <summary>
    ///     Null for an invitation that never arrives: nobody has the name, or its user ignores the owner. The owner must not be able to tell.
    /// </summary>
    public uint? RecipientId { get; set; }

    /// <summary>
    ///     The name as the owner typed it, which is all they see until the invitation is accepted.
    /// </summary>
    [MaxLength(64)]
    public required string RecipientName { get; set; }

    /// <summary>
    ///     The recipient's note. Null until they accept.
    /// </summary>
    public Guid? RecipientNoteId { get; set; }

    /// <summary>
    ///     Whether the recipient may change the title and the content.
    /// </summary>
    public bool CanEdit { get; set; }

    public ShareState State { get; set; }

    /// <summary>
    ///     Only for <see cref="ShareState.Ended" />.
    /// </summary>
    public ShareEndReason? EndReason { get; set; }

    /// <summary>
    ///     The <see cref="SessionDbo.GetDeviceTime" /> of the device that shared the note, so logging out a stranger's device also ends what it shared.
    /// </summary>
    public DateTime DeviceTime { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    ///     Until when the invitation can be accepted. Null without an end, and once it was accepted.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    public DateTime? AcceptedAt { get; set; }

    public virtual NoteDbo? Note { get; set; }

    public virtual UserDbo? Owner { get; set; }

    public virtual UserDbo? Recipient { get; set; }

    public virtual NoteDbo? RecipientNote { get; set; }
}