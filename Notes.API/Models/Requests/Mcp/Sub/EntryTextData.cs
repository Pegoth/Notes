using System.ComponentModel;

namespace Notes.API.Models.Requests.Mcp.Sub;

public class EntryTextData
{
    public required Guid EntryId { get; set; }

    [Description("The entry's whole new text.")]
    public required string Text { get; set; }
}
