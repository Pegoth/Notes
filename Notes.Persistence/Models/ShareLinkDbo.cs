using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notes.Persistence.Models;

/// <summary>
///     A link that shares a note with whoever has it: with users of the server, who accept it like an invitation, or with everyone (<see cref="IsPublic" />).
/// </summary>
public class ShareLinkDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    public Guid NoteId { get; set; }

    /// <summary>
    ///     The secret part of the link. Stored readable, unlike session tokens, so its owner can copy the link again. Never log it.
    /// </summary>
    [MaxLength(64)]
    public required string Token { get; set; }

    /// <summary>
    ///     Whether the note is shown to anyone, without a login and read only.
    /// </summary>
    public bool IsPublic { get; set; }

    /// <summary>
    ///     What someone who accepts the link may do. Always false for public ones.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    ///     Whether the link is deleted when it was accepted or opened once.
    /// </summary>
    public bool SingleUse { get; set; }

    /// <inheritdoc cref="ShareDbo.DeviceTime" />
    public DateTime DeviceTime { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    ///     Until when the link works. Null without an end.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>
    ///     How often a public link was opened.
    /// </summary>
    public int OpenCount { get; set; }

    public DateTime? LastOpenedAt { get; set; }

    public virtual NoteDbo? Note { get; set; }
}