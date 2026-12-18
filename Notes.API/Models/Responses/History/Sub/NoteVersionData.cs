using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.History.Sub;

/// <summary>
///     A snapshot of a note's content.
/// </summary>
public class NoteVersionData
{
    /// <summary>
    ///     Never reused; gives the order of the versions.
    /// </summary>
    public required long Id { get; set; }

    public required Guid NoteId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this version.
    /// </summary>
    public required long Revision { get; set; }

    public required NoteVersionKind Kind { get; set; }

    /// <summary>
    ///     The session that made the version, while it exists.
    /// </summary>
    public uint? SessionId { get; set; }

    public SessionKind? SessionKind { get; set; }

    public string? DeviceName { get; set; }

    public string? UserAgent { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     The last edit merged into this version.
    /// </summary>
    public required DateTime UpdatedAt { get; set; }

    public required NoteType Type { get; set; }

    public required string Title { get; set; }

    /// <summary>
    ///     The content of text notes. Null for checklists.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     The content of checklists. Null for text notes.
    /// </summary>
    public List<ChecklistItemData>? Items { get; set; }

    /// <summary>
    ///     The group at the time, which may be gone.
    /// </summary>
    public Guid? GroupId { get; set; }

    public required string SortKey { get; set; }

    public required bool Pinned { get; set; }
}
