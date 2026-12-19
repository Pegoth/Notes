using Notes.API.Models.Responses.Mcp.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Mcp;

public class VersionResponse
{
    public required VersionSummaryData Version { get; set; }

    public required NoteType Type { get; set; }

    public required ContentData Content { get; set; }
}
