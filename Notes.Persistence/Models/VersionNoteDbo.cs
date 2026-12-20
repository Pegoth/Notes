using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     What a version did to one note. It holds both sides, so it needs no older version to show or undo the change.
/// </summary>
public class VersionNoteDbo
{
    /// <summary>
    ///     Never reused (AUTOINCREMENT), so it gives the order of a note's changes.
    /// </summary>
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    public long VersionId { get; set; }

    public Guid NoteId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this change.
    /// </summary>
    public long Revision { get; set; }

    public VersionChangeKind Kind { get; set; }

    /// <summary>
    ///     The note before the version. Null when it was created or restored.
    /// </summary>
    public NoteSnapshot? Before { get; set; }

    /// <summary>
    ///     The note after the version. Null when it was deleted. Without a body when that is the same as in <see cref="Before" />.
    /// </summary>
    public NoteSnapshot? After { get; set; }

    public virtual VersionDbo? Version { get; set; }

    public virtual NoteDbo? Note { get; set; }
}