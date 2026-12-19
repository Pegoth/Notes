using System.ComponentModel;

namespace Notes.API.Models.Requests.Mcp.Sub;

public class NewEntryData
{
    [Description("At most 2000 characters.")]
    public required string Text { get; set; }

    public bool Checked { get; set; }

    [Description("0 for a top entry, 1 for a sub-entry of the last entry with depth 0 before it, and so on, at most 7.")]
    public int Depth { get; set; }
}
