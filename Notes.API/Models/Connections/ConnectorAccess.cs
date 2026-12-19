using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Connections;

/// <summary>
///     What a connection may do, as of the current request.
/// </summary>
public sealed class ConnectorAccess(uint userId, ConnectionDbo connection)
{
    private readonly Dictionary<Guid, GroupAccess> _groups = connection.Groups.ToDictionary(g => g.GroupId, g => g.Access);

    public uint UserId => userId;

    public uint SessionId => connection.SessionId;

    public bool Can(ConnectionAction action)
        => connection.Actions.Contains(action)
        || action switch
           {
               ConnectionAction.TickEntries => connection.Actions.Contains(ConnectionAction.EditNotes),
               ConnectionAction.ViewHistory => connection.Actions.Contains(ConnectionAction.RestoreVersions),
               _                            => false
           };

    /// <summary>
    ///     The access to a group's notes, or to the notes without a group. The group may be gone: its old note versions still follow it.
    /// </summary>
    public GroupAccess GetAccess(Guid? groupId)
        => groupId is { } id
               ? _groups.GetValueOrDefault(id, connection.OtherGroups)
               : connection.Ungrouped;

    public bool CanRead(Guid? groupId)
        => GetAccess(groupId) is not GroupAccess.None;

    public bool CanWrite(Guid? groupId)
        => GetAccess(groupId) is GroupAccess.Full;
}
