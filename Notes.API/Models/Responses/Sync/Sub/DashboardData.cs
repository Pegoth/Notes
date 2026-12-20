namespace Notes.API.Models.Responses.Sync.Sub;

public class DashboardData
{
    public required Guid Id { get; set; }

    /// <summary>
    ///     Empty for tombstones.
    /// </summary>
    public required string Name { get; set; }

    public required string SortKey { get; set; }

    public required int Columns { get; set; }

    public required int Rows { get; set; }

    /// <summary>
    ///     Empty for tombstones. Ordered by page, then by note.
    /// </summary>
    public required List<DashboardItemData> Items { get; set; }

    public required long Revision { get; set; }

    public required DateTime CreatedAt { get; set; }

    public required DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     True for tombstones.
    /// </summary>
    public required bool Deleted { get; set; }
}
