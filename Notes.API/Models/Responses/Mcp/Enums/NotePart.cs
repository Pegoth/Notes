namespace Notes.API.Models.Responses.Mcp.Enums;

/// <summary>
///     What of a note can change and be restored on its own.
/// </summary>
public enum NotePart
{
    Title,

    /// <summary>
    ///     The text or the checklist, as a whole.
    /// </summary>
    Body,
    Pin,
    Group
}