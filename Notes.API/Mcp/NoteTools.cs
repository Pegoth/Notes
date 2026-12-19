using System.ComponentModel;
using ModelContextProtocol.Server;
using Notes.API.Models.Requests.Mcp.Sub;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Services;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Mcp;

/// <summary>
///     Reading, writing and organizing notes.
/// </summary>
public sealed class NoteTools(ConnectorNotesService notes)
{
    private const string GroupDescription = "A group's id from list_groups, or \"none\" for the notes without a group.";

    [ToolAccess]
    [McpServerTool(Name = "search_notes", Title = "Search notes", ReadOnly = true, OpenWorld = false)]
    [Description("Finds notes whose title or content contains every word of the query, or lists all notes without one. Returns a short preview of each: read the whole note with get_note.")]
    public Task<NoteListResponse> Search
    (
        [Description("Words to find, in any order. Case and accents don't matter, and parts of words match.")] string? query = null,
        [Description("Only the notes of this group. " + GroupDescription)]
        string? group = null,
        [Description("Only notes of this type.")]
        NoteType? type = null,
        [Description("Most recently changed first, instead of the order in the app (pinned notes first).")]
        bool recentFirst = false,
        [Description("The nextOffset of the previous page.")]
        int offset = 0,
        [Description("Notes per page, at most 50.")]
        int limit = 20,
        CancellationToken cancellationToken = default
    )
        => notes.Search(query,
                        group,
                        type,
                        recentFirst,
                        offset,
                        limit,
                        cancellationToken);

    [ToolAccess]
    [McpServerTool(Name = "get_note", Title = "Read a note", ReadOnly = true, OpenWorld = false)]
    [Description("Reads a note. A text note has content.text, a checklist content.entries: a flat list where depth gives the nesting. Long notes come in pages: while nextOffset is given, "
               + "there is more.")]
    public Task<NoteResponse> Get
    (
        Guid noteId,
        [Description("The nextOffset of the previous page.")]
        int offset = 0,
        CancellationToken cancellationToken = default
    )
        => notes.Get(noteId, offset, cancellationToken);

    [ToolAccess(ConnectionAction.CreateNotes)]
    [McpServerTool(Name = "create_note", Title = "Create a note", Destructive = false, OpenWorld = false)]
    [Description("Adds a text note (with text) or a checklist (with entries) at the top of the notes. Formatting uses the app's tags such as ${b}bold${/b}, not Markdown.")]
    public Task<NoteChangedResponse> Create
    (
        [Description("One line, at most 500 characters, without formatting.")] string? title = null,
        [Description("The content of a text note, at most 100000 characters.")]
        string? text = null,
        [Description("The entries of a checklist, sub-entries after their parent, at most 2000.")]
        NewEntryData[]? entries = null,
        [Description("The note's group; without it the note is in none. " + GroupDescription)]
        string? group = null,
        CancellationToken cancellationToken = default
    )
        => notes.Create(title, text, entries, group, cancellationToken);

    [ToolAccess(ConnectionAction.EditNotes)]
    [McpServerTool(Name = "replace_in_note", Title = "Edit a part of a note", Destructive = false, OpenWorld = false)]
    [Description("Replaces a part of a text note and leaves the rest as it is. The best way to change, add to or remove from a text: to add, repeat the text before the new part.")]
    public Task<NoteChangedResponse> Replace
    (
        Guid noteId,
        [Description("The text to replace, exactly as it is in the note. It must be there only once, unless replaceAll is set.")]
        string oldText,
        [Description("The text to put in its place. Empty removes the old text.")]
        string newText,
        [Description("Replace every occurrence.")]
        bool replaceAll = false,
        CancellationToken cancellationToken = default
    )
        => notes.Replace(noteId, oldText, newText, replaceAll, cancellationToken);

    [ToolAccess(ConnectionAction.EditNotes)]
    [McpServerTool(Name = "update_note", Title = "Rewrite a note", Destructive = true, OpenWorld = false)]
    [Description("Changes a note's title, or a text note's whole text. What isn't given stays. The new text replaces everything, so read every page of the note first; use replace_in_note for "
               + "smaller changes.")]
    public Task<NoteChangedResponse> Update
    (
        Guid noteId,
        [Description("The note's revision from get_note. The change is refused if the note was changed since.")]
        long revision,
        [Description("One line, at most 500 characters, without formatting.")]
        string? title = null,
        [Description("The whole new text, at most 100000 characters. Not for checklists.")]
        string? text = null,
        CancellationToken cancellationToken = default
    )
        => notes.Update(noteId, revision, title, text, cancellationToken);

    [ToolAccess(ConnectionAction.OrganizeNotes)]
    [McpServerTool(Name = "organize_note", Title = "Move or pin a note", Destructive = false, OpenWorld = false)]
    [Description("Moves a note to another group, pins or unpins it, or places it right before or after another note. Pinned notes are listed before the others, each part in its own order.")]
    public Task<NoteChangedResponse> Organize
    (
        Guid noteId,
        [Description("The group to move the note to. " + GroupDescription)]
        string? group = null,
        bool? pinned = null,
        [Description("Place the note right before this one.")]
        Guid? beforeNoteId = null,
        [Description("Place the note right after this one.")]
        Guid? afterNoteId = null,
        CancellationToken cancellationToken = default
    )
        => notes.Organize(noteId,
                          group,
                          pinned,
                          beforeNoteId,
                          afterNoteId,
                          cancellationToken);

    [ToolAccess(ConnectionAction.DeleteNotes)]
    [McpServerTool(Name = "delete_note", Title = "Delete a note", Destructive = true, OpenWorld = false)]
    [Description("Deletes a note on all of the user's devices. The user can bring it back from the app's History page for some time.")]
    public Task<NoteChangedResponse> Delete(Guid noteId, CancellationToken cancellationToken = default)
        => notes.Delete(noteId, cancellationToken);
}