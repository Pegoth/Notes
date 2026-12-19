using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Requests.Connections.Sub;

/// <summary>
///     What a connected AI app may do. Reading needs no action.
/// </summary>
public class ConnectionPermissionsData
{
    public required ConnectionAction[] Actions { get; set; }

    /// <summary>
    ///     The access to groups that aren't in <see cref="Groups" />, such as those created later.
    /// </summary>
    public required GroupAccess OtherGroups { get; set; }

    /// <summary>
    ///     The access to notes without a group.
    /// </summary>
    public required GroupAccess Ungrouped { get; set; }

    public required ConnectionGroupData[] Groups { get; set; }
}
