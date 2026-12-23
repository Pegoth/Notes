namespace Notes.API.Models.Responses.Public.Sub;

/// <summary>
///     One checklist entry with its children.
/// </summary>
public class PublicItemData
{
    public required string Text { get; set; }

    public required bool Checked { get; set; }

    public required List<PublicItemData> Children { get; set; }
}