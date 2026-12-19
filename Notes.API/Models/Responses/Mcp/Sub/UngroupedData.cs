namespace Notes.API.Models.Responses.Mcp.Sub;

/// <summary>
///     The notes without a group.
/// </summary>
public class UngroupedData
{
    public required int Notes { get; set; }

    public required bool CanChange { get; set; }
}
