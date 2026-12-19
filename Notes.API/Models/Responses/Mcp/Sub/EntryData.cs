namespace Notes.API.Models.Responses.Mcp.Sub;

/// <summary>
///     A checklist entry in a flat list, where the depth gives the nesting: AI apps handle recursive schemas badly, and a flat list can be paged.
/// </summary>
public class EntryData
{
    public required Guid Id { get; set; }

    public required int Depth { get; set; }

    public required bool Checked { get; set; }

    public required string Text { get; set; }
}
