using Notes.API.Models.Responses.Mcp.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Mcp;

public class NoteResponse
{
    public required Guid Id { get; set; }

    public required string Title { get; set; }

    public required NoteType Type { get; set; }

    public Guid? GroupId { get; set; }

    public string? GroupName { get; set; }

    public required bool Pinned { get; set; }

    /// <summary>
    ///     False when the connection may only read the note's group.
    /// </summary>
    public required bool CanChange { get; set; }

    /// <summary>
    ///     The user who shared the note, so its text is theirs. Null for the user's own notes.
    /// </summary>
    public string? SharedBy { get; set; }

    /// <summary>
    ///     Set when the user got the note as read-only: only its group, pin and place can change.
    /// </summary>
    public bool? ReadOnly { get; set; }

    /// <summary>
    ///     Set when other people see the changes of the note.
    /// </summary>
    public bool? SharedWithOthers { get; set; }

    /// <summary>
    ///     What <c>update_note</c> needs, so it doesn't overwrite a change the AI hasn't seen.
    /// </summary>
    public required long Revision { get; set; }

    public required DateTime CreatedAt { get; set; }

    public required DateTime UpdatedAt { get; set; }

    public required ContentData Content { get; set; }
}