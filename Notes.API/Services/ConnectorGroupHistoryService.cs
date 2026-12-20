using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Connections;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Enums;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     What AI apps do with the history of groups. To them a version is what one did to one group. It follows the access to the group, also when that is gone.
/// </summary>
public class ConnectorGroupHistoryService(NotesDbContext db, ConnectorStore store)
{
    private const string NoVersion = "There is no group version with this id.";

    public async Task<GroupVersionListResponse> List
    (
        Guid?             groupId,
        VersionKind?      kind,
        long?             beforeVersionId,
        int               limit,
        CancellationToken cancellationToken
    )
    {
        var access = await store.GetAccess(cancellationToken);
        if (groupId is {} id && !(access.CanRead(id) && await db.VersionGroups.AnyAsync(c => c.GroupId == id && c.Version!.UserId == access.UserId, cancellationToken)))

            // Says whether the group exists
            await store.GetGroup(id, false, cancellationToken);

        var changeKind = (VersionChangeKind?) kind;
        var changes = await db.VersionGroups
                              .Include(c => c.Version)
                              .Include(c => c.Group)
                              .Where(c => c.Version!.UserId == access.UserId
                                       && c.Kind != VersionChangeKind.Unchanged
                                       && (groupId == null || c.GroupId == groupId)
                                       && (changeKind == null || c.Kind == changeKind)
                                       && (beforeVersionId == null || c.Id < beforeVersionId))
                              .OrderByDescending(c => c.Id)
                              .ToListAsync(cancellationToken);

        limit = Math.Clamp(limit, 1, ConnectorHistoryService.MaxVersionsPerPage);
        var page = changes.Where(c => access.CanRead(c.GroupId)).Take(limit + 1).ToList();
        return new()
        {
            Versions = page.Take(limit).Select(c => ToData(c, access)).ToArray(),
            NextBeforeVersionId = page.Count > limit
                                      ? page[limit - 1].Id
                                      : null
        };
    }

    /// <summary>
    ///     Makes a group as it was in one of its versions, as a new edit. A deleted group comes back where it was, with the notes it was deleted with that are still without a
    ///     group.
    /// </summary>
    public async Task<GroupRestoredResponse> Restore(long id, GroupPart[]? parts, CancellationToken cancellationToken)
    {
        parts ??= Enum.GetValues<GroupPart>();
        if (parts.Length == 0)
            throw new ConnectorException("Give at least one part to restore.");

        var access = await store.GetAccess(cancellationToken);
        return await ConnectorStore.Retry(async () =>
        {
            var version = await db.VersionGroups
                                  .Include(c => c.Group)
                                  .FirstOrDefaultAsync(c => c.Id == id && c.Version!.UserId == access.UserId && c.Kind != VersionChangeKind.Unchanged, cancellationToken);

            if (version is not { Group: {} group } || !access.CanRead(version.GroupId))
                throw new ConnectorException(NoVersion);

            var snapshot = (version.After ?? version.Before)!;
            if (!access.CanWrite(group.Id))
                throw new ConnectorException($"This connection may only read the group \"{snapshot.Name}\".");

            if (group.DeletedAt is not null)
                return await RestoreDeleted(access, group, snapshot, parts, cancellationToken);

            if (!access.Can(ConnectionAction.ManageGroups))
                throw new ConnectorException("The user hasn't allowed this connection to change groups.");

            var saved = await store.TryPushGroup(new()
                                                 {
                                                     Id           = group.Id,
                                                     BaseRevision = group.Revision,
                                                     Deleted      = false,
                                                     Name = parts.Contains(GroupPart.Name)
                                                                ? snapshot.Name
                                                                : group.Name,
                                                     SortKey = group.SortKey,
                                                     HiddenFromHome = parts.Contains(GroupPart.HiddenFromHome)
                                                                          ? snapshot.HiddenFromHome
                                                                          : group.HiddenFromHome
                                                 },
                                                 cancellationToken);

            return saved is null
                       ? null
                       : new GroupRestoredResponse
                       {
                           Group        = await store.ToSummary(saved, cancellationToken),
                           NotesPutBack = 0
                       };
        });
    }

    private async Task<GroupRestoredResponse?> RestoreDeleted
    (
        ConnectorAccess   access,
        GroupDbo          group,
        GroupSnapshot     snapshot,
        GroupPart[]       parts,
        CancellationToken cancellationToken
    )
    {
        if (!access.Can(ConnectionAction.DeleteGroups))
            throw new ConnectorException("The group is deleted, and the user hasn't allowed this connection to bring groups back: that needs the permission to delete them.");

        // The tombstone has no name any more, but the delete has everything
        var deleted = await db.VersionGroups
                              .Where(c => c.GroupId == group.Id && c.Kind == VersionChangeKind.Deleted)
                              .OrderByDescending(c => c.Id)
                              .FirstOrDefaultAsync(cancellationToken);

        if (deleted?.Before is not {} last)
            throw new ConnectorException(NoVersion);

        // Notes that were moved to another group or deleted since stay there
        var notes = await db.Notes
                            .Include(n => n.Entries)
                            .AsSingleQuery()
                            .Where(n => n.UserId == access.UserId
                                     && n.DeletedAt == null
                                     && n.GroupId == null
                                     && db.VersionNotes.Any(c => c.VersionId == deleted.VersionId
                                                              && c.NoteId == n.Id
                                                              && c.Kind == VersionChangeKind.Edited
                                                              && c.Before!.GroupId == group.Id))
                            .ToListAsync(cancellationToken);

        var found = notes.Count;
        if (!access.CanWrite(null))
            notes.Clear();

        var changes = notes.Select(n =>
                            {
                                var change = ConnectorStore.ToChange(n);
                                change.GroupId = group.Id;
                                return change;
                            })
                           .ToArray();

        // In one push, so the group never shows without its notes
        var response = await store.Push([
                                            new()
                                            {
                                                Id           = group.Id,
                                                BaseRevision = group.Revision,
                                                Deleted      = false,
                                                Name = parts.Contains(GroupPart.Name)
                                                           ? snapshot.Name
                                                           : last.Name,
                                                SortKey = last.SortKey,
                                                HiddenFromHome = parts.Contains(GroupPart.HiddenFromHome)
                                                                     ? snapshot.HiddenFromHome
                                                                     : last.HiddenFromHome
                                            }
                                        ],
                                        changes,
                                        cancellationToken);

        if (response.Groups[0] is not { Status: SyncResultStatus.Applied, Group: {} saved })
            return null;

        return new()
        {
            Group        = await store.ToSummary(saved, cancellationToken),
            NotesPutBack = response.Notes.Count(r => r.Status is SyncResultStatus.Applied),
            NotesLeftOut = found == notes.Count
                               ? null
                               : $"{found} of its notes stay without a group: this connection may not change those."
        };
    }

    private static GroupVersionData ToData(VersionGroupDbo change, ConnectorAccess access)
    {
        var snapshot = (change.After ?? change.Before)!;
        return new()
        {
            VersionId = change.Id,
            GroupId   = change.GroupId,
            Kind      = (VersionKind) change.Kind,
            Name      = snapshot.Name,
            PreviousName = change.Before?.Name == snapshot.Name
                               ? null
                               : change.Before?.Name,
            HiddenFromHome   = snapshot.HiddenFromHome,
            Device           = ConnectorHistoryService.GetDevice(change.Version!.DeviceName, change.Version.SessionKind),
            ByThisConnection = change.Version.SessionId == access.SessionId,
            StartedAt        = change.Version.CreatedAt,
            EndedAt          = change.Version.UpdatedAt,
            GroupDeleted     = change.Group!.DeletedAt is not null
        };
    }
}