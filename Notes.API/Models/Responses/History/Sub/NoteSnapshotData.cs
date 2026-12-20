using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.History.Sub;

/// <summary>
///     A note at one moment.
/// </summary>
public class NoteSnapshotData
{
    public required NoteType Type { get; set; }

    public required string Title { get; set; }

    /// <summary>
    ///     The body of text notes. Null for checklists.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     The body of checklists. Null for text notes.
    /// </summary>
    public List<ChecklistItemData>? Items { get; set; }

    /// <summary>
    ///     The group at the time, which may be gone.
    /// </summary>
    public Guid? GroupId { get; set; }

    public required string SortKey { get; set; }

    public required bool Pinned { get; set; }
}