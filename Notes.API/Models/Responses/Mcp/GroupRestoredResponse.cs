using Notes.API.Models.Responses.Mcp.Sub;

namespace Notes.API.Models.Responses.Mcp;

public class GroupRestoredResponse
{
    public required GroupSummaryData Group { get; set; }

    /// <summary>
    ///     The notes that came back into a deleted group.
    /// </summary>
    public required int NotesPutBack { get; set; }

    /// <summary>
    ///     Why notes of a deleted group stayed outside, if some did.
    /// </summary>
    public string? NotesLeftOut { get; set; }
}