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

    /// <summary>
    ///     The note waits in the page's drawer instead of being on the grid: <see cref="Y" /> is then its place in the drawer, and the other values keep its
    ///     last size on the grid.
    /// </summary>
    public bool InDrawer { get; set; }

    public int X { get; set; }

    /// <summary>
    ///     The row on the grid, or the place in the drawer.
    /// </summary>
    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public virtual DashboardDbo? Dashboard { get; set; }
}