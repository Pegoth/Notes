namespace Notes.API.Models.Responses.Mcp.Enums;

/// <summary>
///     What of a group can change and be restored on its own.
/// </summary>
public enum GroupPart
{
    Name,

    /// <summary>
    ///     Whether the home page leaves out its notes.
    /// </summary>
    HiddenFromHome
}