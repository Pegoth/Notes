using System.ComponentModel;
using ModelContextProtocol.Server;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Services;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Mcp;

/// <summary>
///     Reading and managing groups.
/// </summary>
public sealed class GroupTools(ConnectorGroupsService groups)
{
    private const string NameDescription = "1 to 100 characters, one line.";

    [ToolAccess]
    [McpServerTool(Name = "list_groups", Title = "List groups", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the groups in the order of the app, with their number of notes and whether this connection may change them.")]
    public Task<GroupListResponse> List(CancellationToken cancellationToken = default)
        => groups.List(cancellationToken);

    [ToolAccess(ConnectionAction.ManageGroups)]
    [McpServerTool(Name = "create_group", Title = "Create a group", Destructive = false, OpenWorld = false)]
    [Description("Adds an empty group at the end of the list.")]
    public Task<GroupSummaryData> Create([Description(NameDescription)] string name, CancellationToken cancellationToken = default)
        => groups.Create(name, cancellationToken);

    [ToolAccess(ConnectionAction.ManageGroups)]
    [McpServerTool(Name = "update_group", Title = "Change a group", Destructive = false, OpenWorld = false)]
    [Description("Renames a group, hides its notes from the app's home page or shows them there, or places the group right before or after another one. What isn't given stays.")]
    public Task<GroupSummaryData> Update
    (
        Guid groupId,
        [Description(NameDescription)]
        string? name = null,
        [Description("Whether the home page leaves out the group's notes. They still show on the group's own page.")]
        bool? hiddenFromHome = null,
        [Description("Place the group right before this one.")]
        Guid? beforeGroupId = null,
        [Description("Place the group right after this one.")]
        Guid? afterGroupId = null,
        CancellationToken cancellationToken = default
    )
        => groups.Update(groupId,
                         name,
                         hiddenFromHome,
                         beforeGroupId,
                         afterGroupId,
                         cancellationToken);

    [ToolAccess(ConnectionAction.DeleteGroups)]
    [McpServerTool(Name = "delete_group", Title = "Delete a group", Destructive = true, OpenWorld = false)]
    [Description("Deletes a group. Its notes are kept, without a group. The user can bring it back, with its notes, from the app's History page for some time.")]
    public Task<GroupSummaryData> Delete(Guid groupId, CancellationToken cancellationToken = default)
        => groups.Delete(groupId, cancellationToken);
}