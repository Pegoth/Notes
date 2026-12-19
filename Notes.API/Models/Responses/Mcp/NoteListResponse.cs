using Notes.API.Models.Responses.Mcp.Sub;

namespace Notes.API.Models.Responses.Mcp;

public class NoteListResponse
{
    public required NoteSummaryData[] Notes { get; set; }

    /// <summary>
    ///     Every match, not only this page.
    /// </summary>
    public required int Total { get; set; }

    public int? NextOffset { get; set; }
}
