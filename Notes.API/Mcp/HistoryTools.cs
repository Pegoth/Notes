using System.ComponentModel;
using ModelContextProtocol.Server;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Enums;
using Notes.API.Services;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Mcp;

/// <summary>
///     Reading and restoring note versions.
/// </summary>
public sealed class HistoryTools(ConnectorHistoryService history)
{
    [ToolAccess(ConnectionAction.ViewHistory)]
    [McpServerTool(Name = "list_versions", Title = "List note versions", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the saved versions of one note, or of all notes, newest first, with the device that made them. Every version holds the note as it was after the change, except Deleted ones, "
               + "which hold it as it was before. Find deleted notes with kind Deleted.")]
    public Task<VersionListResponse> List
    (
        [Description("Only the versions of this note.")] Guid? noteId = null,
        [Description("Only the notes of this group: its id from list_groups, or \"none\" for the notes without a group. Deleted notes count as in the group they were deleted from.")]
        string? group = null,
        [Description("Only versions of this kind.")]
        VersionKind? kind = null,
        [Description("The nextBeforeVersionId of the previous page.")]
        long? beforeVersionId = null,
        [Description("Versions per page, at most 100.")]
        int limit = 30,
        CancellationToken cancellationToken = default
    )
        => history.List(noteId,
                        group,
                        kind,
                        beforeVersionId,
                        limit,
                        cancellationToken);

    [ToolAccess(ConnectionAction.ViewHistory)]
    [McpServerTool(Name = "get_version", Title = "Read a note version", ReadOnly = true, OpenWorld = false)]
    [Description("Reads a note version, with its content like get_note. To undo one change but keep later ones, compare it with the version before and edit the note.")]
    public Task<VersionResponse> Get
    (
        long versionId,
        [Description("The nextOffset of the previous page.")]
        int offset = 0,
        CancellationToken cancellationToken = default
    )
        => history.Get(versionId, offset, cancellationToken);

    [ToolAccess(ConnectionAction.RestoreVersions)]
    [McpServerTool(Name = "restore_version", Title = "Restore a note version", Destructive = true, OpenWorld = false)]
    [Description("Gives a note the title and content of one of its versions, or brings a deleted note back. Later changes of the note are replaced, but stay in the history. Its pin, group and place "
               + "don't change.")]
    public Task<NoteChangedResponse> Restore(long versionId, CancellationToken cancellationToken = default)
        => history.Restore(versionId, cancellationToken);
}