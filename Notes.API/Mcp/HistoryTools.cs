using System.ComponentModel;
using ModelContextProtocol.Server;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Enums;
using Notes.API.Services;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Mcp;

/// <summary>
///     Reading the history of notes and groups, and restoring from it.
/// </summary>
public sealed class HistoryTools(ConnectorHistoryService notes, ConnectorGroupHistoryService groups)
{
    private const string PageDescription  = "The nextBeforeVersionId of the previous page.";
    private const string LimitDescription = "Versions per page, at most 100.";

    [ToolAccess(ConnectionAction.ViewHistory)]
    [McpServerTool(Name = "list_versions", Title = "List note versions", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the saved versions of one note, or of all notes, newest first, with what changed and the device that did it. Changes of one device close together are one version. Find deleted "
               + "notes with kind Deleted.")]
    public Task<VersionListResponse> List
    (
        [Description("Only the versions of this note.")] Guid? noteId = null,
        [Description("Only the notes of this group: its id from list_groups, or \"none\" for the notes without a group. Deleted notes count as in the group they were deleted from.")]
        string? group = null,
        [Description("Only versions of this kind.")]
        VersionKind? kind = null,
        [Description(PageDescription)]
        long? beforeVersionId = null,
        [Description(LimitDescription)]
        int limit = 30,
        CancellationToken cancellationToken = default
    )
        => notes.List(noteId,
                      group,
                      kind,
                      beforeVersionId,
                      limit,
                      cancellationToken);

    [ToolAccess(ConnectionAction.ViewHistory)]
    [McpServerTool(Name = "get_version", Title = "Read a note version", ReadOnly = true, OpenWorld = false)]
    [Description("Reads a note as it was after one of its versions, or before it for a Deleted one, with its content like get_note. To undo one change but keep later ones, compare it with before set to "
               + "true, and edit the note.")]
    public Task<VersionResponse> Get
    (
        long versionId,
        [Description("Read the note as it was before the change instead.")]
        bool before = false,
        [Description("The nextOffset of the previous page.")]
        int offset = 0,
        CancellationToken cancellationToken = default
    )
        => notes.Get(versionId, before, offset, cancellationToken);

    [ToolAccess(ConnectionAction.RestoreVersions)]
    [McpServerTool(Name = "restore_version", Title = "Restore a note version", Destructive = true, OpenWorld = false)]
    [Description("Makes a note as get_version shows it, or brings a deleted note back. Later changes are replaced, but stay in the history. The pin and the group also need the permission to organize "
               + "notes: leftOut tells what stayed as it is.")]
    public Task<NoteRestoredResponse> Restore
    (
        long versionId,
        [Description("What to restore, everything if left out. A deleted note comes back with its title and body in any case.")]
        NotePart[]? parts = null,
        CancellationToken cancellationToken = default
    )
        => notes.Restore(versionId, parts, cancellationToken);

    [ToolAccess(ConnectionAction.ViewHistory)]
    [McpServerTool(Name = "list_group_versions", Title = "List group versions", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the saved versions of one group, or of all groups, newest first: when they were created, renamed, hidden from the home page or shown there, deleted and restored, and by which "
               + "device. Find deleted groups with kind Deleted.")]
    public Task<GroupVersionListResponse> ListGroups
    (
        [Description("Only the versions of this group.")] Guid? groupId = null,
        [Description("Only versions of this kind.")]
        VersionKind? kind = null,
        [Description(PageDescription)]
        long? beforeVersionId = null,
        [Description(LimitDescription)]
        int limit = 30,
        CancellationToken cancellationToken = default
    )
        => groups.List(groupId,
                       kind,
                       beforeVersionId,
                       limit,
                       cancellationToken);

    [ToolAccess(ConnectionAction.RestoreVersions, AndOneOf = [ConnectionAction.ManageGroups, ConnectionAction.DeleteGroups])]
    [McpServerTool(Name = "restore_group_version", Title = "Restore a group version", Destructive = true, OpenWorld = false)]
    [Description("Gives a group the name and the hiding of one of its versions (those before the change for a Deleted one), or brings a deleted group back. Its notes then go back into it, except those "
               + "that are in another group or deleted now.")]
    public Task<GroupRestoredResponse> RestoreGroup
    (
        [Description("From list_group_versions.")] long versionId,
        [Description("What to restore, everything if left out.")]
        GroupPart[]? parts = null,
        CancellationToken cancellationToken = default
    )
        => groups.Restore(versionId, parts, cancellationToken);
}