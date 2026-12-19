namespace Notes.API.Models.Responses.Mcp.Sub;

public class GroupSummaryData
{
    public required Guid Id { get; set; }

    public required string Name { get; set; }

    public required int Notes { get; set; }

    /// <summary>
    ///     Its notes are left out of the home page.
    /// </summary>
    public required bool HiddenFromHome { get; set; }

    /// <summary>
    ///     False when the connection may only read the group.
    /// </summary>
    public required bool CanChange { get; set; }
}
