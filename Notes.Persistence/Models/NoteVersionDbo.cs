using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     A snapshot of a note's content. Edits of one session close together update its latest version instead of adding one.
/// </summary>
public class NoteVersionDbo
{
    /// <summary>
    ///     Never reused (AUTOINCREMENT), so it gives the order of the versions.
    /// </summary>
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    public uint UserId { get; set; }

    public Guid NoteId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this version, in the user's sync revisions.
    /// </summary>
    public long Revision { get; set; }

    public NoteVersionKind Kind { get; set; }

    /// <summary>
    ///     The session that made the version. Null once the session is gone, or for imported versions.
    /// </summary>
    public uint? SessionId { get; set; }

    public SessionKind? SessionKind { get; set; }

    /// <summary>
    ///     A copy of the session's device name, so the version keeps it after the session is gone.
    /// </summary>
    [MaxLength(100)]
    public string? DeviceName { get; set; }

    /// <summary>
    ///     A copy of the session's user agent.
    /// </summary>
    [MaxLength(512)]
    public string? UserAgent { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    ///     The last edit merged into this version.
    /// </summary>
    public DateTime UpdatedAt { get; set; }

    public NoteType Type { get; set; }

    [MaxLength(500)]
    public string Title { get; set; } = "";

    /// <summary>
    ///     The content of text notes. Null for checklists.
    /// </summary>
    [MaxLength(100_000)]
    public string? Text { get; set; }

    /// <summary>
    ///     The checklist tree as JSON. Null for text notes.
    /// </summary>
    public string? Items { get; set; }

    /// <summary>
    ///     The group at the time. Not a foreign key: the group may be gone.
    /// </summary>
    public Guid? GroupId { get; set; }

    [MaxLength(256)]
    public required string SortKey { get; set; }

    public bool Pinned { get; set; }

    public virtual UserDbo? User { get; set; }

    public virtual NoteDbo? Note { get; set; }

    public virtual SessionDbo? Session { get; set; }
}
