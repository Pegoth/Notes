using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Public.Sub;

/// <summary>
///     A note as anyone may see it: only its title and content. No ids, because those contain the time they were made.
/// </summary>
public class PublicNoteData
{
    public required NoteType Type { get; set; }

    public required string Title { get; set; }

    /// <summary>
    ///     Null for a checklist.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     Null for a text note.
    /// </summary>
    public List<PublicItemData>? Items { get; set; }
}