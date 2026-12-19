using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Connections;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     What AI apps do with groups.
/// </summary>
public class ConnectorGroupsService(NotesDbContext db, ConnectorStore store)
{
    public async Task<GroupListResponse> List(CancellationToken cancellationToken)
    {
        var access = await store.GetAccess(cancellationToken);
        var groups = await store.GetAllGroups(cancellationToken);
        var counts = await db.Notes
                             .Where(n => n.UserId == access.UserId && n.DeletedAt == null)
                             .GroupBy(n => n.GroupId)
                             .Select(g => new
                              {
                                  GroupId = g.Key,
                                  Notes   = g.Count()
                              })
                             .ToListAsync(cancellationToken);

        return new()
        {
            Groups = groups.Where(g => access.CanRead(g.Id))
                           .Select(g => new GroupSummaryData
                            {
                                Id             = g.Id,
                                Name           = g.Name,
                                Notes          = counts.Find(c => c.GroupId == g.Id)?.Notes ?? 0,
                                HiddenFromHome = g.HiddenFromHome,
                                CanChange      = access.CanWrite(g.Id)
                            })
                           .ToArray(),
            Ungrouped = access.CanRead(null)
                            ? new()
                            {
                                Notes     = counts.Find(c => c.GroupId is null)?.Notes ?? 0,
                                CanChange = access.CanWrite(null)
                            }
                            : null
        };
    }

    /// <summary>
    ///     Adds a group at the end of the list. The connection gets full access to it, or it couldn't see its own group.
    /// </summary>
    public async Task<GroupSummaryData> Create(string name, CancellationToken cancellationToken)
    {
        var access = await store.GetAccess(cancellationToken);
        var groups = await store.GetAllGroups(cancellationToken);
        var group = await store.TryPushGroup(new()
                                             {
                                                 Id             = Guid.CreateVersion7(),
                                                 Deleted        = false,
                                                 Name           = name.Trim(),
                                                 SortKey        = SortKeys.GetBetween(groups.LastOrDefault()?.SortKey, []),
                                                 HiddenFromHome = false
                                             },
                                             cancellationToken);

        if (!access.CanWrite(group!.Id))
        {
            db.ConnectionGroups.Add(new()
            {
                SessionId = access.SessionId,
                GroupId   = group.Id,
                Access    = GroupAccess.Full
            });

            await db.SaveChangesAsync(cancellationToken);
        }

        return ToSummary(group, 0);
    }

    /// <summary>
    ///     Renames a group, hides its notes from the home page, or puts it next to another group.
    /// </summary>
    public async Task<GroupSummaryData> Update
    (
        Guid              id,
        string?           name,
        bool?             hiddenFromHome,
        Guid?             beforeGroupId,
        Guid?             afterGroupId,
        CancellationToken cancellationToken
    )
    {
        if (name is null && hiddenFromHome is null && beforeGroupId is null && afterGroupId is null)
            throw new ConnectorException("Give a name, hiddenFromHome, or a group to place this one next to.");

        var group = await store.EditGroup(id,
                                          async change =>
                                          {
                                              change.Name           = name?.Trim() ?? change.Name;
                                              change.HiddenFromHome = hiddenFromHome ?? change.HiddenFromHome;
                                              if (beforeGroupId is not null || afterGroupId is not null)
                                                  change.SortKey = await GetSortKey(id, beforeGroupId, afterGroupId, cancellationToken);
                                          },
                                          cancellationToken);

        return ToSummary(group, await CountNotes(id, cancellationToken));
    }

    /// <summary>
    ///     Deletes a group. Sync keeps its notes, without a group.
    /// </summary>
    /// <returns>The group as it was.</returns>
    public async Task<GroupSummaryData> Delete(Guid id, CancellationToken cancellationToken)
    {
        // Checks the access before counting anything
        var before = await store.GetGroup(id, true, cancellationToken);
        var notes  = await CountNotes(id, cancellationToken);
        var group = await store.EditGroup(id,
                                          change =>
                                          {
                                              change.Deleted = true;
                                              return Task.CompletedTask;
                                          },
                                          cancellationToken);

        group.Name = before.Name;
        return ToSummary(group, notes);
    }

    private async Task<string> GetSortKey(Guid id, Guid? beforeGroupId, Guid? afterGroupId, CancellationToken cancellationToken)
    {
        if (beforeGroupId is not null && afterGroupId is not null)
            throw new ConnectorException("Give only one of beforeGroupId and afterGroupId.");

        var neighbour = await store.GetGroup((beforeGroupId ?? afterGroupId)!.Value, false, cancellationToken);
        if (neighbour.Id == id)
            throw new ConnectorException("A group can't be placed next to itself.");

        var others = (await store.GetAllGroups(cancellationToken)).Where(g => g.Id != id).ToList();
        var index  = others.FindIndex(g => g.Id == neighbour.Id);
        return index < 0
                   ? throw new ConnectorException("There is no group with this id.")
                   : SortKeys.GetBeside(others.Select(g => g.SortKey).ToList(), index, afterGroupId is not null);
    }

    private Task<int> CountNotes(Guid id, CancellationToken cancellationToken)
        => db.Notes.CountAsync(n => n.GroupId == id && n.DeletedAt == null, cancellationToken);

    private static GroupSummaryData ToSummary(GroupData group, int notes)
        => new()
        {
            Id             = group.Id,
            Name           = group.Name,
            Notes          = notes,
            HiddenFromHome = group.HiddenFromHome,
            CanChange      = true
        };
}
