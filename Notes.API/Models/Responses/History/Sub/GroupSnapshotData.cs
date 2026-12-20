namespace Notes.API.Models.Responses.History.Sub;

/// <summary>
///     A group at one moment.
/// </summary>
public class GroupSnapshotData
{
    public required string Name { get; set; }

    public required bool HiddenFromHome { get; set; }

    public required string SortKey { get; set; }
}