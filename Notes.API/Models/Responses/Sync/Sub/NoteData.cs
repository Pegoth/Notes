using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Sync.Sub;

public class NoteData
{
    public required Guid Id { get; set; }

    public Guid? GroupId { get; set; }

    public required NoteType Type { get; set; }

    /// <summary>
    ///     Empty for tombstones.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    ///     The content of text notes. Null for checklists and tombstones.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     The content of checklists. Null for text notes and tombstones.
    /// </summary>
    public List<ChecklistItemData>? Items { get; set; }

    public required string SortKey { get; set; }

    public required bool Pinned { get; set; }

    public required long Revision { get; set; }

    public required DateTime CreatedAt { get; set; }

    public required DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     True for tombstones.
    /// </summary>
    public required bool Deleted { get; set; }
}