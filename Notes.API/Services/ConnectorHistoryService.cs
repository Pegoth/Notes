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

    // After the name of someone who shares the note, in place of a device
    private const string OtherUser = " (another user)";

    private const string NotAllowedToOrganize = "the user hasn't allowed this connection to organize notes.";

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
                                                           c.Before.Title,
                                                           c.After.Pinned != c.Before.Pinned,

                                                           // The body is there once when it didn't change
                                                           c.After.Text != null || c.After.Items != null,
                                                           c.Version!.SessionId,
                                                           c.Version.SessionKind,
                                                           c.Version.AuthorName != null
                                                               ? c.Version.AuthorName + OtherUser
                                                               : c.Version.DeviceName,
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

    /// <param name="id">The version's id.</param>
    /// <param name="before">Whether to read the note as it was before the change.</param>
    /// <param name="offset">Where the page of the content starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<VersionResponse> Get(long id, bool before, int offset, CancellationToken cancellationToken)
    {
        var access = await store.GetAccess(cancellationToken);
        var (version, noteBefore, noteAfter, note) = await GetVersion(access, id, cancellationToken);
        var snapshot = (before
                            ? noteBefore
                            : noteAfter ?? noteBefore)
                    ?? throw new ConnectorException("There is nothing before this version: it created the note or brought it back.");

        return new()
        {
            Version = ToSummary(version, note, access),
            Type    = snapshot.Type,
            GroupId = snapshot.GroupId,
            Pinned  = snapshot.Pinned,
            Content = ConnectorNotesService.GetContent(snapshot.Text, snapshot.Items, offset)
        };
    }

    /// <summary>
    ///     Makes a note, or parts of it, as it was in one of its versions, as a new edit. The order stays. A deleted note comes back with its title and body in any case.
    /// </summary>
    public async Task<NoteRestoredResponse> Restore(long id, NotePart[]? parts, CancellationToken cancellationToken)
    {
        parts ??= Enum.GetValues<NotePart>();
        if (parts.Length == 0)
            throw new ConnectorException("Give at least one part to restore.");

        var access  = await store.GetAccess(cancellationToken);
        var leftOut = new List<string>();
        var note = await ConnectorStore.Retry(async () =>
        {
            leftOut.Clear();
            var (version, before, after, state) = await GetVersion(access, id, cancellationToken);
            if (!access.CanWrite(state.GroupId))
                throw new ConnectorException(state.GroupId is null
                                                 ? "This connection may only read the notes without a group."
                                                 : "This connection may only read the notes of this group.");

            var stored = await db.Notes
                                 .Include(n => n.Entries)
                                 .Include(n => n.ReceivedShare)
                                 .AsSingleQuery()
                                 .FirstOrDefaultAsync(n => n.Id == version.NoteId, cancellationToken);

            // Moved, deleted or restored between the two reads: look again
            if (stored is null || stored.DeletedAt is not null != state.Deleted || !state.Deleted && stored.GroupId != state.GroupId)
                return null;

            var change   = ConnectorStore.ToChange(stored);
            var snapshot = (after ?? before)!;
            if (state.Deleted || parts.Contains(NotePart.Title))
                change.Title = snapshot.Title;

            if (state.Deleted || parts.Contains(NotePart.Body))
            {
                change.Type  = snapshot.Type;
                change.Text  = snapshot.Text;
                change.Items = snapshot.Items;
            }

            // A received note that the user may only read keeps what its owner wrote
            if (!state.Deleted && stored.ReceivedShare is { CanEdit: false })
            {
                if (change.Title != stored.Title)
                    leftOut.Add($"Title: {ConnectorStore.ReadOnlyNote}");

                change.Title = stored.Title;
                if (NoteContent.HasChanged(stored, change))
                    leftOut.Add($"Body: {ConnectorStore.ReadOnlyNote}");

                change.Type  = stored.Type;
                change.Text  = stored.Text;
                change.Items = SyncMaps.ToItemData(stored);
            }

            if (state.Deleted)
            {
                // Back where it was deleted, if that is wanted. Being put there isn't organizing
                change.SortKey = state.SortKey;
                change.Pinned  = parts.Contains(NotePart.Pin) && state.Pinned;
                change.GroupId = await GetRestoreGroup(access,
                                                       parts.Contains(NotePart.Group)
                                                           ? state.GroupId
                                                           : null,
                                                       cancellationToken);
            }

            if (parts.Contains(NotePart.Pin) && change.Pinned != snapshot.Pinned)
                if (access.Can(ConnectionAction.OrganizeNotes))
                    change.Pinned = snapshot.Pinned;
                else
                    leftOut.Add($"Pin: {NotAllowedToOrganize}");

            if (parts.Contains(NotePart.Group) && change.GroupId != snapshot.GroupId)
                if (await GetMoveProblem(access, snapshot.GroupId, cancellationToken) is {} problem)
                    leftOut.Add($"Group: {problem}");
                else
                    change.GroupId = snapshot.GroupId;

            return await store.TryPushNote(change, cancellationToken);
        });

        return new()
        {
            NoteId   = note.Id,
            Title    = note.Title,
            Revision = note.Revision,
            LeftOut = leftOut.Count == 0
                          ? null
                          : leftOut.ToArray()
        };
    }

    /// <summary>
    ///     Why a note can't go back to the group it was in, or null when it can.
    /// </summary>
    private async Task<string?> GetMoveProblem(ConnectorAccess access, Guid? groupId, CancellationToken cancellationToken)
    {
        if (!access.Can(ConnectionAction.OrganizeNotes))
            return NotAllowedToOrganize;

        if (!access.CanWrite(groupId))
            return groupId is null
                       ? "this connection may not put notes outside the groups."
                       : "this connection may only read the group it was in.";

        return groupId is null || await IsLive(access, groupId.Value, cancellationToken)
                   ? null
                   : "the group it was in is gone.";
    }

    private Task<bool> IsLive(ConnectorAccess access, Guid groupId, CancellationToken cancellationToken)
        => db.Groups.AnyAsync(g => g.Id == groupId && g.UserId == access.UserId && g.DeletedAt == null, cancellationToken);

    /// <summary>
    ///     The group a deleted note goes back to: the one it was deleted from, or none when that is gone.
    /// </summary>
    private async Task<Guid?> GetRestoreGroup(ConnectorAccess access, Guid? groupId, CancellationToken cancellationToken)
    {
        if (groupId is not null && await IsLive(access, groupId.Value, cancellationToken))
            return groupId;

        if (access.CanWrite(null))
            return null;

        throw new ConnectorException(groupId is null
                                         ? "This connection may not put notes outside the groups."
                                         : "The note's group is gone, and this connection may not put notes outside the groups.");
    }

    /// <summary>
    ///     A version with the note before and after the change. One of them is null when the version created, restored or deleted it.
    /// </summary>
    private async Task<(VersionRow Version, NoteSnapshotData? Before, NoteSnapshotData? After, NoteState Note)> GetVersion
    (
        ConnectorAccess   access,
        long              id,
        CancellationToken cancellationToken
    )
    {
        var change = await db.VersionNotes
                             .Include(c => c.Version)
                             .FirstOrDefaultAsync(c => c.Id == id && c.Version!.UserId == access.UserId && c.Kind != VersionChangeKind.Unchanged, cancellationToken);

        if (change is { Version: {} version })
        {
            var after = HistoryMaps.GetAfter(change);
            var row = new VersionRow(change.Id,
                                     change.NoteId,
                                     change.Kind,
                                     change.Before?.GroupId,
                                     change.After?.GroupId,
                                     (after ?? change.Before)!.Title,
                                     change.Before?.Title,
                                     change.After?.Pinned != change.Before?.Pinned,
                                     change.After is { Text: not null } or { Items: not null },
                                     version.SessionId,
                                     version.SessionKind,
                                     version.AuthorName is {} author
                                         ? author + OtherUser
                                         : version.DeviceName,
                                     version.CreatedAt,
                                     version.UpdatedAt);

            var notes = await GetNotes(access, change.NoteId, cancellationToken);
            if (CanRead(access, row) && notes.TryGetValue(change.NoteId, out var note))
                return (row, HistoryMaps.ToData(change.Before), HistoryMaps.ToData(after), note);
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
            Changed          = GetChanged(version),
            Device           = GetDevice(version.DeviceName, version.SessionKind),
            ByThisConnection = version.SessionId == access.SessionId,
            StartedAt        = version.CreatedAt,
            EndedAt          = version.UpdatedAt,
            NoteDeleted      = note.Deleted
        };

    private static NotePart[]? GetChanged(VersionRow version)
    {
        if (version.Kind is not VersionChangeKind.Edited)
            return null;

        var parts = new List<NotePart>();
        if (version.Title != version.TitleBefore)
            parts.Add(NotePart.Title);

        if (version.BodyChanged)
            parts.Add(NotePart.Body);

        if (version.PinChanged)
            parts.Add(NotePart.Pin);

        if (version.GroupBefore != version.GroupAfter)
            parts.Add(NotePart.Group);

        return parts.ToArray();
    }

    /// <summary>
    ///     What made a version, as the app's History calls it.
    /// </summary>
    public static string? GetDevice(string? name, SessionKind? kind)
        => name
        ?? kind switch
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
        string?           TitleBefore,
        bool              PinChanged,
        bool              BodyChanged,
        uint?             SessionId,
        SessionKind?      SessionKind,
        string?           DeviceName,
        DateTime          CreatedAt,
        DateTime          UpdatedAt
    );
}