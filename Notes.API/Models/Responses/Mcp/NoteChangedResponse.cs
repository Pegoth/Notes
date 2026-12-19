namespace Notes.API.Models.Responses.Mcp;

/// <summary>
///     The result of every tool that changes a note.
/// </summary>
public class NoteChangedResponse
{
    public required Guid NoteId { get; set; }

    public required string Title { get; set; }

    /// <summary>
    ///     Null once the note is deleted.
    /// </summary>
    public long? Revision { get; set; }

    /// <summary>
    ///     The ids of the entries that were added, in the order they were given.
    /// </summary>
    public Guid[]? EntryIds { get; set; }
}
