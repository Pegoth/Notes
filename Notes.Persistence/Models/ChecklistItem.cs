namespace Notes.Persistence.Models;

/// <summary>
///     One checklist entry, stored as part of <see cref="NoteDbo.Items" />.
/// </summary>
public class ChecklistItem
{
    public Guid Id { get; set; }

    public string Text { get; set; } = "";

    public bool Checked { get; set; }

    /// <summary>
    ///     Only meaningful on entries with children. Synced, so every device shows the same state.
    /// </summary>
    public bool Collapsed { get; set; }

    public List<ChecklistItem> Children { get; set; } = [];
}