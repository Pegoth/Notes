using System.ComponentModel.DataAnnotations;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     A note at one moment: its title, its body and its place.
/// </summary>
public class NoteSnapshot
{
    public NoteType Type { get; set; }

    [MaxLength(500)]
    public required string Title { get; set; }

    /// <summary>
    ///     The body of text notes. Null for checklists, and for a body that is the same as in the version's other snapshot (<see cref="Items" /> is null too then).
    /// </summary>
    [MaxLength(100_000)]
    public string? Text { get; set; }

    /// <summary>
    ///     The checklist tree as JSON. Null for text notes.
    /// </summary>
    public string? Items { get; set; }

    /// <summary>
    ///     Not a foreign key: the group may be gone.
    /// </summary>
    public Guid? GroupId { get; set; }

    [MaxLength(256)]
    public required string SortKey { get; set; }

    public bool Pinned { get; set; }
}