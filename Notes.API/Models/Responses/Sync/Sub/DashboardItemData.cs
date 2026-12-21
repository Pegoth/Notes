namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     Where one note sits on one page of a dashboard, in grid cells.
/// </summary>
public class DashboardItemData
{
    /// <summary>
    ///     The group whose page this is, or null for the home page.
    /// </summary>
    public required Guid? Page { get; set; }

    public required Guid NoteId { get; set; }

    /// <summary>
    ///     The note waits in the page's drawer: <c>y</c> is its place there (ascending), and the other values keep its last size on the grid.
    /// </summary>
    public required bool InDrawer { get; set; }

    /// <summary>
    ///     0 or more; <c>x + width</c> is at most the dashboard's columns.
    /// </summary>
    public required int X { get; set; }

    /// <summary>
    ///     0 to 100 000: the row, or the place in the drawer.
    /// </summary>
    public required int Y { get; set; }

    /// <summary>
    ///     1 or more.
    /// </summary>
    public required int Width { get; set; }

    /// <summary>
    ///     1 to 100.
    /// </summary>
    public required int Height { get; set; }
}