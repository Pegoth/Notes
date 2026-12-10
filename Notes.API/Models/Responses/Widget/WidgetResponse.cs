using Notes.API.Models.Responses.Widget.Sub;

namespace Notes.API.Models.Responses.Widget;

public class WidgetResponse
{
    /// <summary>
    ///     The user's sync revision, also sent as the ETag.
    /// </summary>
    public required long Revision { get; set; }

    /// <summary>
    ///     Live groups, alphabetically.
    /// </summary>
    public required WidgetGroupData[] Groups { get; set; }

    /// <summary>
    ///     Live notes in their manual order.
    /// </summary>
    public required WidgetNoteData[] Notes { get; set; }
}