using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Connections;
using Notes.API.Models.Responses.History.Sub;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Enums;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     What AI apps do with the history of notes. To them a version is what one did to one note. It shows only when the connection may read the note's group now, and the groups the
///     note was in before and after the change, so the text of a group that is off limits stays hidden after the note was moved. A deleted note counts as in the group it was
///     deleted from.
/// </summary>
public class ConnectorHistoryService(NotesDbContext db, ConnectorStore store)
{
    public const int MaxVersionsPerPage = 100;

    public async Task<VersionListResponse> List
    (
        Guid?             noteId,
        string?           group,
        VersionKind?      kind,
        long?             beforeVersionId,
        int               limit,
        CancellationToken cancellationToken
    )
    {
        var access = await store.GetAccess(cancellationToken);
        var groupId = group is null
                          ? null
                          : ConnectorStore.ParseGroup(group);

        if (groupId is {} id)
            await store.GetGroup(id, false, cancellationToken);

        var notes = await GetNotes(access, noteId, cancellationToken);
        if (noteId is not null && notes.Count == 0)
            throw new ConnectorException("There is no note with this id.");

        // Every change the server keeps is a short list without the content
        var changeKind = (VersionChangeKind?) kind;
        var versions = await db.VersionNotes
                               .Where(c => c.Version!.UserId == access.UserId
                                        && c.Kind != VersionChangeKind.Unchanged
                                        && (noteId == null || c.NoteId == noteId)
                                        && (changeKind == null || c.Kind == changeKind)
                                        && (beforeVersionId == null || c.Id < beforeVersionId))
                               .OrderByDescending(c => c.Id)
                               .Select(c => new VersionRow(c.Id,
                                                           c.NoteId,
                                                           c.Kind,
                                                           c.Before!.GroupId,
                                                           c.After!.GroupId,
                                                           c.After.Title ?? c.Before.Title,
                                                           c.Version!.SessionId,
                                                           c.Version.SessionKind,
                                                           c.Version.DeviceName,
                                                           c.Version.CreatedAt,
                                                           c.Version.UpdatedAt))
                               .ToListAsync(cancellationToken);

        limit = Math.Clamp(limit, 1, MaxVersionsPerPage);
        var page = versions.Where(v => notes.TryGetValue(v.NoteId, out var note) && CanRead(access, v) && (group is null || note.GroupId == groupId))
                           .Take(limit + 1)
                           .ToList();

        return new()
        {
            Versions = page.Take(limit).Select(v => ToSummary(v, notes[v.NoteId], access)).ToArray(),
            NextBeforeVersionId = page.Count > limit
                                      ? page[limit - 1].Id
                                      : null
        };
    }

    public async Task<VersionResponse> Get(long id, int offset, CancellationToken cancellationToken)
    {
        var access = await store.GetAccess(cancellationToken);
        var (version, snapshot, note) = await GetVersion(access, id, cancellationToken);
        return new()
        {
            Version = ToSummary(version, note, access),
            Type    = snapshot.Type,
            Content = ConnectorNotesService.GetContent(snapshot.Text, snapshot.Items, offset)
        };
    }

    /// <summary>
    ///     Gives a note the content of one of its versions, as a new edit. The pin, the group and the order stay. A deleted note comes back where it was.
    /// </summary>
    public async Task<NoteChangedResponse> Restore(long id, CancellationToken cancellationToken)
    {
        var access = await store.GetAccess(cancellationToken);
        var note = await ConnectorStore.Retry(async () =>
        {
            var (version, snapshot, state) = await GetVersion(access, id, cancellationToken);
            if (!access.CanWrite(state.GroupId))
                throw new ConnectorException(state.GroupId is null
                                                 ? "This connection may only read the notes without a group."
                                                 : "This connection may only read the notes of this group.");

            var stored = await db.Notes
                                 .Include(n => n.Entries)
                                 .AsSingleQuery()
                                 .FirstOrDefaultAsync(n => n.Id == version.NoteId, cancellationToken);

            // Moved, deleted or restored between the two reads: look again
            if (stored is null || stored.DeletedAt is not null != state.Deleted || !state.Deleted && stored.GroupId != state.GroupId)
                return null;

            var change = ConnectorStore.ToChange(stored);
            if (state.Deleted)
            {
                change.GroupId = await GetRestoreGroup(access, state.GroupId, cancellationToken);
                change.SortKey = state.SortKey;
                change.Pinned  = state.Pinned;
            }

            change.Type  = snapshot.Type;
            change.Title = snapshot.Title;
            change.Text  = snapshot.Text;
            change.Items = snapshot.Items;
            return await store.TryPushNote(change, cancellationToken);
        });

        return new()
        {
            NoteId   = note.Id,
            Title    = note.Title,
            Revision = note.Revision
        };
    }

    /// <summary>
    ///     The group a deleted note goes back to: the one it was deleted from, or none when that is gone.
    /// </summary>
    private async Task<Guid?> GetRestoreGroup(ConnectorAccess access, Guid? groupId, CancellationToken cancellationToken)
    {
        if (groupId is null || await db.Groups.AnyAsync(g => g.Id == groupId && g.UserId == access.UserId && g.DeletedAt == null, cancellationToken))
            return groupId;

        return access.CanWrite(null)
                   ? null
                   : throw new ConnectorException("The note's group is gone, and this connection may not put notes outside the groups.");
    }

    /// <summary>
    ///     A version with the note as it was after the change, or before it for a delete.
    /// </summary>
    private async Task<(VersionRow Version, NoteSnapshotData Snapshot, NoteState Note)> GetVersion(ConnectorAccess access, long id, CancellationToken cancellationToken)
    {
        var change = await db.VersionNotes
                             .Include(c => c.Version)
                             .FirstOrDefaultAsync(c => c.Id == id && c.Version!.UserId == access.UserId && c.Kind != VersionChangeKind.Unchanged, cancellationToken);

        if (change is { Version: {} version } && HistoryMaps.ToData(HistoryMaps.GetAfter(change) ?? change.Before) is {} snapshot)
        {
            var row = new VersionRow(change.Id,
                                     change.NoteId,
                                     change.Kind,
                                     change.Before?.GroupId,
                                     change.After?.GroupId,
                                     snapshot.Title,
                                     version.SessionId,
                                     version.SessionKind,
                                     version.DeviceName,
                                     version.CreatedAt,
                                     version.UpdatedAt);

            var notes = await GetNotes(access, change.NoteId, cancellationToken);
            if (CanRead(access, row) && notes.TryGetValue(change.NoteId, out var note))
                return (row, snapshot, note);
        }

        throw new ConnectorException("There is no version with this id.");
    }

    /// <summary>
    ///     The notes that the connection may read where they are now, deleted ones included.
    /// </summary>
    private async Task<Dictionary<Guid, NoteState>> GetNotes(ConnectorAccess access, Guid? noteId, CancellationToken cancellationToken)
    {
        var live = await db.Notes
                           .Where(n => n.UserId == access.UserId && n.DeletedAt == null && (noteId == null || n.Id == noteId))
                           .Select(n => new NoteState(n.Id, false, n.GroupId, n.SortKey, n.Pinned))
                           .ToListAsync(cancellationToken);

        // A tombstone has no group, but its latest change still has the one it was deleted from
        var deleted = await db.VersionNotes
                              .Where(c => c.Version!.UserId == access.UserId
                                       && c.Kind == VersionChangeKind.Deleted
                                       && c.Note!.DeletedAt != null
                                       && (noteId == null || c.NoteId == noteId)
                                       && !db.VersionNotes.Any(o => o.NoteId == c.NoteId && o.Id > c.Id))
                              .Select(c => new NoteState(c.NoteId, true, c.Before!.GroupId, c.Before.SortKey, c.Before.Pinned))
                              .ToListAsync(cancellationToken);

        // A note restored between the two reads is in neither, one deleted in both
        return live.Concat(deleted).DistinctBy(n => n.Id).Where(n => access.CanRead(n.GroupId)).ToDictionary(n => n.Id);
    }

    /// <summary>
    ///     Whether the connection may read the groups that the note was in before and after the change.
    /// </summary>
    private static bool CanRead(ConnectorAccess access, VersionRow version)
        => (version.Kind is VersionChangeKind.Created or VersionChangeKind.Restored || access.CanRead(version.GroupBefore))
        && (version.Kind is VersionChangeKind.Deleted || access.CanRead(version.GroupAfter));

    private static VersionSummaryData ToSummary(VersionRow version, NoteState note, ConnectorAccess access)
        => new()
        {
            VersionId        = version.Id,
            NoteId           = version.NoteId,
            Title            = version.Title,
            Kind             = (VersionKind) version.Kind,
            Device           = version.DeviceName ?? GetDevice(version.SessionKind),
            ByThisConnection = version.SessionId == access.SessionId,
            StartedAt        = version.CreatedAt,
            EndedAt          = version.UpdatedAt,
            NoteDeleted      = note.Deleted
        };

    private static string? GetDevice(SessionKind? kind)
        => kind switch
        {
            SessionKind.Web       => "Web browser",
            SessionKind.App       => "Android app",
            SessionKind.Connector => "Connected app",
            _                     => null
        };

    /// <summary>
    ///     Where a note is now, or was when it was deleted.
    /// </summary>
    private sealed record NoteState(Guid Id, bool Deleted, Guid? GroupId, string SortKey, bool Pinned);

    /// <summary>
    ///     A version without its content. Its id is that of the change.
    /// </summary>
    private sealed record VersionRow
    (
        long              Id,
        Guid              NoteId,
        VersionChangeKind Kind,
        Guid?             GroupBefore,
        Guid?             GroupAfter,
        string            Title,
        uint?             SessionId,
        SessionKind?      SessionKind,
        string?           DeviceName,
        DateTime          CreatedAt,
        DateTime          UpdatedAt
    );
}