using Notes.API.Models.Responses.Mcp.Sub;

namespace Notes.API.Models.Responses.Mcp;

public class GroupListResponse
{
    /// <summary>
    ///     In the app's order.
    /// </summary>
    public required GroupSummaryData[] Groups { get; set; }

    /// <summary>
    ///     Null when the connection may not read the notes without a group.
    /// </summary>
    public UngroupedData? Ungrouped { get; set; }
}
