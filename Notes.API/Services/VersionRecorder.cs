using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notes.API.Models.Configs;
using Notes.API.Models.Sync;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     Writes the history: what a transaction changes in a user's notes and groups goes into one version, which may continue the user's newest one.
/// </summary>
public class VersionRecorder(NotesDbContext db, IOptionsMonitor<HistoryConfig> historyConfig)
{
    public const int DefaultMergeWithinMinutes = 10;

    /// <summary>
    ///     Finds the version that these changes continue: the user's newest one, when the same session or other user wrote it within the merge window. Deleting or bringing
    ///     back something it already changed starts a new version, because one change per note couldn't hold both. So does deleting a group with notes it changed: each
    ///     note's change must say that the note was in the group, or restoring the group wouldn't find it.
    /// </summary>
    /// <param name="push">The changes.</param>
    /// <param name="noteIds">The notes that may change.</param>
    /// <param name="deletedNoteIds">Those of them that are deleted.</param>
    /// <param name="groupIds">The groups that may change.</param>
    /// <param name="deletedGroupIds">Those of them that are deleted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task FindVersion
    (
        PushState           push,
        IReadOnlyList<Guid> noteIds,
        IReadOnlyList<Guid> deletedNoteIds,
        IReadOnlyList<Guid> groupIds,
        IReadOnlyList<Guid> deletedGroupIds,
        CancellationToken   cancellationToken
    )
    {
        var mergeWindow = TimeSpan.FromMinutes(historyConfig.CurrentValue.MergeWithinMinutes ?? DefaultMergeWithinMinutes);
        if (push.Session is null && push.Author is null || mergeWindow <= TimeSpan.Zero)
            return;

        var version = await db.Versions
                              .AsTracking()
                              .Where(v => v.UserId == push.UserId)
                              .OrderByDescending(v => v.Id)
                              .FirstOrDefaultAsync(cancellationToken);

        if (version is null || !push.IsMadeByAuthor(version) || push.Now - version.UpdatedAt > mergeWindow)
            return;

        var startsNew = await db.VersionGroups.AnyAsync(c => c.VersionId == version.Id
                                                          && groupIds.Contains(c.GroupId)
                                                          && (c.Kind == VersionChangeKind.Deleted || deletedGroupIds.Contains(c.GroupId)),
                                                        cancellationToken)
                     || await db.VersionNotes.AnyAsync(c => c.VersionId == version.Id
                                                         && (noteIds.Contains(c.NoteId) && (c.Kind == VersionChangeKind.Deleted || deletedNoteIds.Contains(c.NoteId))
                                                          || c.Note!.GroupId != null && deletedGroupIds.Contains(c.Note.GroupId.Value)),
                                                       cancellationToken);

        if (!startsNew)
            push.Version = version;
    }

    /// <summary>
    ///     Loads what the continued version did to these notes.
    /// </summary>
    public async Task LoadNoteChanges(PushState push, IReadOnlyList<Guid> noteIds, CancellationToken cancellationToken)
    {
        if (push.Version is not {} version)
            return;

        foreach (var change in await db.VersionNotes.AsTracking().Where(c => c.VersionId == version.Id && noteIds.Contains(c.NoteId)).ToListAsync(cancellationToken))
            push.NoteChanges[change.NoteId] = change;
    }

    /// <summary>
    ///     Loads what the continued version did to these groups.
    /// </summary>
    public async Task LoadGroupChanges(PushState push, IReadOnlyList<Guid> groupIds, CancellationToken cancellationToken)
    {
        if (push.Version is not {} version)
            return;

        foreach (var change in await db.VersionGroups.AsTracking().Where(c => c.VersionId == version.Id && groupIds.Contains(c.GroupId)).ToListAsync(cancellationToken))
            push.GroupChanges[change.GroupId] = change;
    }

    /// <summary>
    ///     Adds what happened to the note to the version.
    /// </summary>
    /// <param name="push">The changes.</param>
    /// <param name="note">The note after the change; for a delete, before its content is cleared.</param>
    /// <param name="kind">What happened to it.</param>
    /// <param name="before">The note before the change, or null when it is new or comes back.</param>
    public void Record(PushState push, NoteDbo note, VersionChangeKind kind, NoteSnapshot? before)
    {
        var version = TouchVersion(push);
        if (push.NoteChanges.TryGetValue(note.Id, out var change))
        {
            // The version holds the note from before its first change
            kind   = HistoryMaps.Merge(change.Kind, kind);
            before = change.Before ?? before;
        }
        else
        {
            change = new()
            {
                NoteId = note.Id,
                Kind   = VersionChangeKind.Unchanged
            };

            version.Notes.Add(change);
            push.NoteChanges[note.Id] = change;
        }

        var wasVisible = change.Kind is not VersionChangeKind.Unchanged;
        HistoryMaps.SetChange(change,
                              kind,
                              kind is VersionChangeKind.Created or VersionChangeKind.Restored
                                  ? null
                                  : before,
                              kind is VersionChangeKind.Deleted
                                  ? null
                                  : HistoryMaps.ToSnapshot(note));

        change.Revision   =  version.Revision;
        version.NoteCount += GetCountChange(wasVisible, change.Kind);
    }

    /// <inheritdoc cref="Record(PushState, NoteDbo, VersionChangeKind, NoteSnapshot)" />
    public void Record(PushState push, GroupDbo group, VersionChangeKind kind, GroupSnapshot? before)
    {
        var version = TouchVersion(push);
        if (push.GroupChanges.TryGetValue(group.Id, out var change))
        {
            kind   = HistoryMaps.Merge(change.Kind, kind);
            before = change.Before ?? before;
        }
        else
        {
            change = new()
            {
                GroupId = group.Id,
                Kind    = VersionChangeKind.Unchanged
            };

            version.Groups.Add(change);
            push.GroupChanges[group.Id] = change;
        }

        var wasVisible = change.Kind is not VersionChangeKind.Unchanged;
        HistoryMaps.SetChange(change,
                              kind,
                              kind is VersionChangeKind.Created or VersionChangeKind.Restored
                                  ? null
                                  : before,
                              kind is VersionChangeKind.Deleted
                                  ? null
                                  : HistoryMaps.ToSnapshot(group));

        change.Revision    =  version.Revision;
        version.GroupCount += GetCountChange(wasVisible, change.Kind);
    }

    private static int GetCountChange(bool wasVisible, VersionChangeKind kind)
        => (kind is VersionChangeKind.Unchanged
                ? 0
                : 1)
         - (wasVisible
                ? 1
                : 0);

    /// <summary>
    ///     The version of these changes, which the first one creates unless they continue one.
    /// </summary>
    private VersionDbo TouchVersion(PushState push)
    {
        if (push.Version is null)
        {
            push.Version = new()
            {
                UserId      = push.UserId,
                SessionId   = push.Session?.Id,
                SessionKind = push.Session?.Kind,
                DeviceName  = push.Session?.DeviceName,
                UserAgent   = push.Session?.UserAgent,
                AuthorId    = push.Author?.Id,
                AuthorName  = push.Author?.UserName,
                CreatedAt   = push.Now
            };

            db.Versions.Add(push.Version);
        }

        push.Version.UpdatedAt = push.Now;
        push.Version.Revision  = push.GetRevision();
        return push.Version;
    }
}