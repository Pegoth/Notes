using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Widget.Sub;

public class WidgetNoteData
{
    public required Guid Id { get; set; }

    public Guid? GroupId { get; set; }

    public required NoteType Type { get; set; }

    public required string Title { get; set; }

    public required bool Pinned { get; set; }

    /// <summary>
    ///     The content of text notes. Null for checklists.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     The content of checklists, with the synced collapse state. Null for text notes.
    /// </summary>
    public List<ChecklistItemData>? Items { get; set; }
}