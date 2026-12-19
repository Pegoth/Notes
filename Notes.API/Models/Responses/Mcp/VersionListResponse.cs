using Notes.API.Models.Responses.Mcp.Sub;

namespace Notes.API.Models.Responses.Mcp;

public class VersionListResponse
{
    /// <summary>
    ///     Newest first.
    /// </summary>
    public required VersionSummaryData[] Versions { get; set; }

    /// <summary>
    ///     The <c>beforeVersionId</c> of the next page, or null on the last one.
    /// </summary>
    public long? NextBeforeVersionId { get; set; }
}
