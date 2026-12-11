namespace Notes.API.Models.Responses.Sync.Sub;

public class GroupData
{
    public required Guid Id { get; set; }

    /// <summary>
    ///     Empty for tombstones.
    /// </summary>
    public required string Name { get; set; }

    public required string SortKey { get; set; }

    public required bool HiddenFromHome { get; set; }

    public required long Revision { get; set; }

    public required DateTime CreatedAt { get; set; }

    public required DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     True for tombstones.
    /// </summary>
    public required bool Deleted { get; set; }
}