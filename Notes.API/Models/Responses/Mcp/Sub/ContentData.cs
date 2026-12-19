namespace Notes.API.Models.Responses.Mcp.Sub;

/// <summary>
///     A page of a note's content.
/// </summary>
public class ContentData
{
    /// <summary>
    ///     Null for checklists.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     Null for text notes.
    /// </summary>
    public EntryData[]? Entries { get; set; }

    /// <summary>
    ///     The length of the whole content, in characters or entries.
    /// </summary>
    public required int Total { get; set; }

    /// <summary>
    ///     The offset of the next page, or null on the last one.
    /// </summary>
    public int? NextOffset { get; set; }
}
