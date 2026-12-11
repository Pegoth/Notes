namespace Notes.API.Models.Responses.Widget.Sub;

public class WidgetGroupData
{
    public required Guid Id { get; set; }

    public required string Name { get; set; }

    /// <summary>
    ///     The All widget leaves the group's notes out.
    /// </summary>
    public required bool HiddenFromHome { get; set; }
}