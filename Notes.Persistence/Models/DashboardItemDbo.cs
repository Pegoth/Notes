namespace Notes.Persistence.Models;

/// <summary>
///     Where one note sits on one page of a dashboard, in grid cells.
/// </summary>
public class DashboardItemDbo
{
    public Guid DashboardId { get; set; }

    /// <summary>
    ///     The group whose page this is, or <see cref="Guid.Empty" /> for the home page. No foreign key, so the layout outlives a deleted group.
    /// </summary>
    public Guid Page { get; set; }

    /// <summary>
    ///     No foreign key, so the layout outlives a deleted note.
    /// </summary>
    public Guid NoteId { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public virtual DashboardDbo? Dashboard { get; set; }
}
