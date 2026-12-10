namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     One checklist entry with its children.
/// </summary>
public class ChecklistItemData
{
    /// <summary>
    ///     Unique within the note.
    /// </summary>
    public required Guid Id { get; set; }

    public required string Text { get; set; }

    public required bool Checked { get; set; }

    /// <summary>
    ///     Only meaningful on entries with children.
    /// </summary>
    public required bool Collapsed { get; set; }

    public required List<ChecklistItemData> Children { get; set; }
}