using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Mcp.Sub;

public class NoteSummaryData
{
    public required Guid Id { get; set; }

    public required string Title { get; set; }

    public required NoteType Type { get; set; }

    public Guid? GroupId { get; set; }

    public required bool Pinned { get; set; }

    /// <summary>
    ///     The user who shared the note. Null for the user's own notes.
    /// </summary>
    public string? SharedBy { get; set; }

    public required DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     The start of the content, or the part around the first match.
    /// </summary>
    public required string Preview { get; set; }

    /// <summary>
    ///     Null for text notes.
    /// </summary>
    public int? Entries { get; set; }

    /// <summary>
    ///     Null for text notes.
    /// </summary>
    public int? CheckedEntries { get; set; }
}