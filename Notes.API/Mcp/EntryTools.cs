using System.ComponentModel;
using ModelContextProtocol.Server;
using Notes.API.Models.Requests.Mcp.Sub;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Services;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Mcp;

/// <summary>
///     Changing the entries of checklists.
/// </summary>
public sealed class EntryTools(ConnectorNotesService notes)
{
    private const string BeforeDescription = "Right before this entry, at its level.";
    private const string AfterDescription  = "Right after this entry, at its level.";
    private const string ParentDescription = "At the end of this entry's sub-entries.";

    [ToolAccess(ConnectionAction.EditNotes)]
    [McpServerTool(Name = "add_entries", Title = "Add checklist entries", Destructive = false, OpenWorld = false)]
    [Description("Adds entries to a checklist: at its end, or at the one place given. Entries may be nested up to 8 levels.")]
    public Task<NoteChangedResponse> Add
    (
        Guid noteId,
        [Description("The new entries, sub-entries after their parent.")]
        NewEntryData[] entries,
        [Description(BeforeDescription)]
        Guid? beforeEntryId = null,
        [Description(AfterDescription)]
        Guid? afterEntryId = null,
        [Description(ParentDescription)]
        Guid? parentEntryId = null,
        CancellationToken cancellationToken = default
    )
        => notes.AddEntries(noteId, entries, new(beforeEntryId, afterEntryId, parentEntryId), cancellationToken);

    [ToolAccess(ConnectionAction.EditNotes)]
    [McpServerTool(Name = "update_entries", Title = "Edit checklist entries", Destructive = false, OpenWorld = false)]
    [Description("Changes the text of checklist entries. Their ticks, places and sub-entries stay.")]
    public Task<NoteChangedResponse> Update(Guid noteId, EntryTextData[] entries, CancellationToken cancellationToken = default)
        => notes.UpdateEntries(noteId, entries, cancellationToken);

    [ToolAccess(ConnectionAction.TickEntries)]
    [McpServerTool(Name = "check_entries", Title = "Tick checklist entries", Destructive = false, OpenWorld = false)]
    [Description("Ticks or unticks checklist entries. Their sub-entries get the same tick, as in the app.")]
    public Task<NoteChangedResponse> Check
    (
        Guid   noteId,
        Guid[] entryIds,
        [Description("False to untick.")]
        bool isChecked = true,
        CancellationToken cancellationToken = default
    )
        => notes.CheckEntries(noteId, entryIds, isChecked, cancellationToken);

    [ToolAccess(ConnectionAction.EditNotes)]
    [McpServerTool(Name = "move_entry", Title = "Move a checklist entry", Destructive = false, OpenWorld = false)]
    [Description("Moves a checklist entry with its sub-entries to the one place given, or to the end of the checklist.")]
    public Task<NoteChangedResponse> Move
    (
        Guid noteId,
        Guid entryId,
        [Description(BeforeDescription)]
        Guid? beforeEntryId = null,
        [Description(AfterDescription)]
        Guid? afterEntryId = null,
        [Description(ParentDescription)]
        Guid? parentEntryId = null,
        CancellationToken cancellationToken = default
    )
        => notes.MoveEntry(noteId, entryId, new(beforeEntryId, afterEntryId, parentEntryId), cancellationToken);

    [ToolAccess(ConnectionAction.EditNotes)]
    [McpServerTool(Name = "remove_entries", Title = "Remove checklist entries", Destructive = true, OpenWorld = false)]
    [Description("Removes checklist entries with their sub-entries. To mark something as done, tick it with check_entries instead.")]
    public Task<NoteChangedResponse> Remove(Guid noteId, Guid[] entryIds, CancellationToken cancellationToken = default)
        => notes.RemoveEntries(noteId, entryIds, cancellationToken);
}