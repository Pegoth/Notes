using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Connections;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     What AI apps do with note versions. A version shows only when the connection may read both the note's group now and the group it was in then, so the text of a group that is
///     off limits stays hidden after the note was moved. A deleted note counts as in the group it was deleted from.
/// </summary>
public class ConnectorHistoryService(NotesDbContext db, ConnectorStore store)
{
    public const int MaxVersionsPerPage = 100;

    public async Task<VersionListResponse> List
    (
        Guid?             noteId,
        string?           group,
        NoteVersionKind?  kind,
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

        // Every version the server keeps is a short list without the content
        var versions = await db.NoteVersions
                               .Where(v => v.UserId == access.UserId
                                        && (noteId == null || v.NoteId == noteId)
                                        && (kind == null || v.Kind == kind)
                                        && (beforeVersionId == null || v.Id < beforeVersionId))
                               .OrderByDescending(v => v.Id)
                               .Select(v => new VersionRow(v.Id,
                                                           v.NoteId,
                                                           v.GroupId,
                                                           v.Title,
                                                           v.Kind,
                                                           v.SessionId,
                                                           v.SessionKind,
                                                           v.DeviceName,
                                                           v.CreatedAt,
                                                           v.UpdatedAt))
                               .ToListAsync(cancellationToken);

        limit = Math.Clamp(limit, 1, MaxVersionsPerPage);
        var page = versions.Where(v => notes.TryGetValue(v.NoteId, out var note) && access.CanRead(v.GroupId) && (group is null || note.GroupId == groupId))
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
        var (version, note) = await GetVersion(access, id, cancellationToken);

        var data = HistoryMaps.ToData(version);
        var row = new VersionRow(version.Id,
                                 version.NoteId,
                                 version.GroupId,
                                 version.Title,
                                 version.Kind,
                                 version.SessionId,
                                 version.SessionKind,
                                 version.DeviceName,
                                 version.CreatedAt,
                                 version.UpdatedAt);

        return new()
        {
            Version = ToSummary(row, note, access),
            Type    = version.Type,
            Content = ConnectorNotesService.GetContent(data.Text, data.Items, offset)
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
            var (version, state) = await GetVersion(access, id, cancellationToken);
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

            var data = HistoryMaps.ToData(version);
            change.Type  = data.Type;
            change.Title = data.Title;
            change.Text  = data.Text;
            change.Items = data.Items;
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

    private async Task<(NoteVersionDbo Version, NoteState Note)> GetVersion(ConnectorAccess access, long id, CancellationToken cancellationToken)
    {
        var version = await db.NoteVersions.FirstOrDefaultAsync(v => v.Id == id && v.UserId == access.UserId, cancellationToken);
        if (version is not null && access.CanRead(version.GroupId))
        {
            var notes = await GetNotes(access, version.NoteId, cancellationToken);
            if (notes.TryGetValue(version.NoteId, out var note))
                return (version, note);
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

        // A tombstone has no group, but its latest version still has the one it was deleted from
        var deleted = await db.NoteVersions
                              .Where(v => v.UserId == access.UserId
                                       && v.Note!.DeletedAt != null
                                       && (noteId == null || v.NoteId == noteId)
                                       && !db.NoteVersions.Any(o => o.NoteId == v.NoteId && o.Id > v.Id))
                              .Select(v => new NoteState(v.NoteId, true, v.GroupId, v.SortKey, v.Pinned))
                              .ToListAsync(cancellationToken);

        // A note restored between the two reads is in neither, one deleted in both
        return live.Concat(deleted).DistinctBy(n => n.Id).Where(n => access.CanRead(n.GroupId)).ToDictionary(n => n.Id);
    }

    private static VersionSummaryData ToSummary(VersionRow version, NoteState note, ConnectorAccess access)
        => new()
        {
            VersionId        = version.Id,
            NoteId           = version.NoteId,
            Title            = version.Title,
            Kind             = version.Kind,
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
    ///     A version without its content.
    /// </summary>
    private sealed record VersionRow
    (
        long            Id,
        Guid            NoteId,
        Guid?           GroupId,
        string          Title,
        NoteVersionKind Kind,
        uint?           SessionId,
        SessionKind?    SessionKind,
        string?         DeviceName,
        DateTime        CreatedAt,
        DateTime        UpdatedAt
    );
}