using Microsoft.EntityFrameworkCore;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Requests.Sync;
using Notes.API.Models.Requests.Sync.Sub;
using Notes.API.Models.Responses.Sync;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Converters;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

public class SyncService
(
    NotesDbContext       db,
    TimeProvider         time,
    ILogger<SyncService> logger
) : ISyncService
{
    private static readonly ChecklistItemsComparer ItemsComparer = new();

    public async Task<SyncPullResponse?> Pull(uint userId, long since, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("sync.pull");

        // One snapshot, so the cursor matches the rows
        await using var transaction = await db.Database.BeginDeferredTransactionAsync(cancellationToken);

        var user = await db.Users
                           .Where(u => u.Id == userId)
                           .Select(u => new
                            {
                                u.SyncRevision,
                                u.PurgedRevision
                            })
                           .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
            return null;

        // Tombstones the client hasn't seen may be purged already, and a cursor ahead of the server means the database was restored
        var full = since == 0 || since < user.PurgedRevision || since > user.SyncRevision;

        var groups = db.Groups.Where(g => g.UserId == userId);
        var notes  = db.Notes.Where(n => n.UserId == userId);
        if (full)
        {
            groups = groups.Where(g => g.DeletedAt == null);
            notes  = notes.Where(n => n.DeletedAt == null);
        }
        else
        {
            groups = groups.Where(g => g.Revision > since);
            notes  = notes.Where(n => n.Revision > since);
        }

        var response = new SyncPullResponse
        {
            Cursor = user.SyncRevision,
            Full   = full,
            Groups = await groups.OrderBy(g => g.Revision).Select(SyncMaps.GetGroupMap()).ToArrayAsync(cancellationToken),
            Notes  = await notes.OrderBy(n => n.Revision).Select(SyncMaps.GetNoteMap()).ToArrayAsync(cancellationToken)
        };

        activity?.SetTag("user.id", userId);
        activity?.SetTag("full", full);
        activity?.SetTag("groups", response.Groups.Length);
        activity?.SetTag("notes", response.Notes.Length);
        logger.LogDebug("User {UserId} pulled {Groups} groups and {Notes} notes since {Since} (full: {Full}, cursor: {Cursor}).",
                        userId,
                        response.Groups.Length,
                        response.Notes.Length,
                        since,
                        full,
                        response.Cursor);

        return response;
    }

    public async Task<SyncPushResponse?> Push(uint userId, SyncPushRequest request, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("sync.push");

        // Immediate transaction, so pushes run one at a time and every push gets its own revision
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return null;

        var push = new PushState(user, time.GetUtcNow().UtcDateTime);

        // Saved in between, so the notes see the groups of this push
        var groups = await PushGroups(push, request.Groups, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var notes = await PushNotes(push, request.Notes, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        var conflicts = groups.Count(r => r.Status is SyncResultStatus.Conflict) + notes.Count(r => r.Status is SyncResultStatus.Conflict);
        var rejected  = groups.Count(r => r.Status is SyncResultStatus.Rejected) + notes.Count(r => r.Status is SyncResultStatus.Rejected);

        activity?.SetTag("user.id", userId);
        activity?.SetTag("groups", groups.Length);
        activity?.SetTag("notes", notes.Length);
        activity?.SetTag("conflicts", conflicts);
        activity?.SetTag("rejected", rejected);
        activity?.SetTag("revision", push.NewRevision);
        logger.LogInformation("User {UserId} pushed {Groups} group and {Notes} note changes: {Conflicts} conflicts, {Rejected} rejected, revision {Revision}.",
                              userId,
                              groups.Length,
                              notes.Length,
                              conflicts,
                              rejected,
                              user.SyncRevision);

        return new()
        {
            Groups = groups,
            Notes  = notes
        };
    }

    /// <summary>
    ///     What one push shares between its changes.
    /// </summary>
    private sealed class PushState(UserDbo user, DateTime now)
    {
        public uint UserId => user.Id;

        public DateTime Now => now;

        /// <summary>
        ///     The revision of this push, or null while nothing was applied.
        /// </summary>
        public long? NewRevision { get; private set; }

        /// <summary>
        ///     Notes that left a group deleted by this push, with their revision before that.
        /// </summary>
        public Dictionary<Guid, long> MovedNotes { get; } = [];

        /// <summary>
        ///     The revision of this push. The first call takes the user's next sync revision.
        /// </summary>
        public long GetRevision()
            => NewRevision ??= ++user.SyncRevision;
    }

    #region Limits
    public const int MaxChangesPerPush  = 200;
    public const int MaxGroupNameLength = 100;
    public const int MaxTitleLength     = 500;
    public const int MaxTextLength      = 100_000;
    public const int MaxSortKeyLength   = 256;
    public const int MaxChecklistItems  = 2000;
    public const int MaxChecklistDepth  = 8;
    public const int MaxItemTextLength  = 2000;
    #endregion

    #region Groups
    private async Task<GroupSyncResultData[]> PushGroups(PushState push, GroupChangeData[] changes, CancellationToken cancellationToken)
    {
        var ids = changes.Select(c => c.Id).Distinct().ToList();
        var existing = await db.Groups
                               .AsTracking()
                               .Where(g => ids.Contains(g.Id))
                               .ToDictionaryAsync(g => g.Id, cancellationToken);

        var deletedIds = new List<Guid>();
        var results    = new GroupSyncResultData[changes.Length];
        for (var i = 0; i < changes.Length; i++)
            results[i] = PushGroup(push, changes[i], existing, deletedIds);

        if (deletedIds.Count == 0)
            return results;

        // Deleting a group keeps its notes: they leave the group with the same revision
        var revision = push.GetRevision();
        var orphans = await db.Notes
                              .AsTracking()
                              .Where(n => n.UserId == push.UserId && n.DeletedAt == null && n.GroupId != null && deletedIds.Contains(n.GroupId.Value))
                              .ToListAsync(cancellationToken);

        foreach (var note in orphans)
        {
            push.MovedNotes.TryAdd(note.Id, note.Revision);
            note.GroupId  = null;
            note.Revision = revision;
        }

        return results;
    }

    private GroupSyncResultData PushGroup(PushState push, GroupChangeData change, Dictionary<Guid, GroupDbo> existing, List<Guid> deletedIds)
    {
        existing.TryGetValue(change.Id, out var group);

        // Never reveal anything about another user's row
        if (group is not null && group.UserId != push.UserId)
            return LogRejected(GroupRejected(change.Id, ErrorCodes.IdConflict), push.UserId, "group");

        if (ValidateGroup(change) is {} message)
            return LogRejected(GroupRejected(change.Id, ErrorCodes.Invalid, message), push.UserId, "group");

        if (group is null)
        {
            // Nothing to delete
            if (change.Deleted)
                return GroupResult(change.Id, SyncResultStatus.Applied, null);

            // Also recreates a group whose tombstone was purged: edit beats delete
            group = new()
            {
                Id        = change.Id,
                UserId    = push.UserId,
                Name      = change.Name,
                Revision  = push.GetRevision(),
                CreatedAt = push.Now,
                UpdatedAt = push.Now
            };

            db.Groups.Add(group);
            existing[group.Id] = group;
            return GroupResult(change.Id, SyncResultStatus.Applied, group);
        }

        if (change.BaseRevision != group.Revision)
            return GroupResult(change.Id, SyncResultStatus.Conflict, group);

        if (change.Deleted)
        {
            if (group.DeletedAt is null)
            {
                group.Name      = "";
                group.DeletedAt = push.Now;
                group.UpdatedAt = push.Now;
                group.Revision  = push.GetRevision();
                deletedIds.Add(group.Id);
            }
        }

        // A tombstone comes back when the client saw the delete and still kept its edit
        else if (group.DeletedAt is not null || group.Name != change.Name)
        {
            group.Name      = change.Name;
            group.DeletedAt = null;
            group.UpdatedAt = push.Now;
            group.Revision  = push.GetRevision();
        }

        return GroupResult(change.Id, SyncResultStatus.Applied, group);
    }

    private static string? ValidateGroup(GroupChangeData change)
    {
        if (change.Id == Guid.Empty)
            return "The id is empty.";

        return change.Deleted || IsGroupName(change.Name)
                   ? null
                   : $"The name must be 1 to {MaxGroupNameLength} characters long, not blank and without control characters.";
    }

    private static bool IsGroupName(string? name)
        => name is { Length: > 0 and <= MaxGroupNameLength } && !string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl);

    private static GroupSyncResultData GroupResult(Guid id, SyncResultStatus status, GroupDbo? group)
        => new()
        {
            Id     = id,
            Status = status,
            Group = group is null
                        ? null
                        : SyncMaps.ToData(group)
        };

    private static GroupSyncResultData GroupRejected(Guid id, string error, string? message = null)
        => new()
        {
            Id      = id,
            Status  = SyncResultStatus.Rejected,
            Error   = error,
            Message = message
        };

    private GroupSyncResultData LogRejected(GroupSyncResultData result, uint userId, string kind)
    {
        logger.LogWarning("Rejected a {Kind} change of user {UserId}: {Id} {Error} {Message}",
                          kind,
                          userId,
                          result.Id,
                          result.Error,
                          result.Message);

        return result;
    }
    #endregion

    #region Notes
    private async Task<NoteSyncResultData[]> PushNotes(PushState push, NoteChangeData[] changes, CancellationToken cancellationToken)
    {
        var ids = changes.Select(c => c.Id).Distinct().ToList();
        var existing = await db.Notes
                               .AsTracking()
                               .Where(n => ids.Contains(n.Id))
                               .ToDictionaryAsync(n => n.Id, cancellationToken);

        var groupIds = changes.Select(c => c.GroupId).OfType<Guid>().Distinct().ToList();
        var liveGroupIds = (await db.Groups
                                    .Where(g => g.UserId == push.UserId && g.DeletedAt == null && groupIds.Contains(g.Id))
                                    .Select(g => g.Id)
                                    .ToListAsync(cancellationToken)).ToHashSet();

        var results = new NoteSyncResultData[changes.Length];
        for (var i = 0; i < changes.Length; i++)
            results[i] = PushNote(push, changes[i], existing, liveGroupIds);

        return results;
    }

    private NoteSyncResultData PushNote(PushState push, NoteChangeData change, Dictionary<Guid, NoteDbo> existing, HashSet<Guid> liveGroupIds)
    {
        existing.TryGetValue(change.Id, out var note);

        // Never reveal anything about another user's row
        if (note is not null && note.UserId != push.UserId)
            return LogRejected(NoteRejected(change.Id, ErrorCodes.IdConflict), push.UserId, "note");

        if (ValidateNote(change) is {} message)
            return LogRejected(NoteRejected(change.Id, ErrorCodes.Invalid, message), push.UserId, "note");

        if (note is null)
        {
            // Nothing to delete
            if (change.Deleted)
                return NoteResult(change.Id, SyncResultStatus.Applied, null);

            // Also recreates a note whose tombstone was purged: edit beats delete
            note = new()
            {
                Id        = change.Id,
                UserId    = push.UserId,
                SortKey   = change.SortKey,
                CreatedAt = push.Now
            };

            SetContent(push, note, change, liveGroupIds);
            db.Notes.Add(note);
            existing[note.Id] = note;
            return NoteResult(change.Id, SyncResultStatus.Applied, note);
        }

        // A note that left a group deleted by this push still matches the revision it had before
        var baseMatches = change.BaseRevision == note.Revision || push.MovedNotes.TryGetValue(note.Id, out var before) && change.BaseRevision == before;
        if (!baseMatches)
            return NoteResult(change.Id, SyncResultStatus.Conflict, note);

        if (change.Deleted)
        {
            if (note.DeletedAt is null)
            {
                note.GroupId   = null;
                note.Title     = "";
                note.Text      = null;
                note.Items     = null;
                note.DeletedAt = push.Now;
                note.UpdatedAt = push.Now;
                note.Revision  = push.GetRevision();
            }
        }
        else if (note.DeletedAt is not null || HasChanged(note, change, liveGroupIds))
            SetContent(push, note, change, liveGroupIds);

        return NoteResult(change.Id, SyncResultStatus.Applied, note);
    }

    /// <summary>
    ///     Copies a validated change into the note, brings back a tombstone (the client kept its edit after seeing the delete), and gives it the push's revision.
    /// </summary>
    private static void SetContent(PushState push, NoteDbo note, NoteChangeData change, HashSet<Guid> liveGroupIds)
    {
        note.GroupId   = GetGroupId(change, liveGroupIds);
        note.Type      = change.Type;
        note.Title     = change.Title;
        note.Text      = change.Text;
        note.Items     = GetItems(change);
        note.SortKey   = change.SortKey;
        note.DeletedAt = null;
        note.UpdatedAt = push.Now;
        note.Revision  = push.GetRevision();
    }

    private static bool HasChanged(NoteDbo note, NoteChangeData change, HashSet<Guid> liveGroupIds)
        => note.GroupId != GetGroupId(change, liveGroupIds)
        || note.Type != change.Type
        || note.Title != change.Title
        || note.Text != change.Text
        || note.SortKey != change.SortKey
        || !ItemsComparer.Equals(note.Items, GetItems(change));

    /// <summary>
    ///     The change's group, or null when it is missing, deleted or someone else's.
    /// </summary>
    private static Guid? GetGroupId(NoteChangeData change, HashSet<Guid> liveGroupIds)
        => change.GroupId is {} groupId && liveGroupIds.Contains(groupId)
               ? groupId
               : null;

    private static List<ChecklistItem>? GetItems(NoteChangeData change)
        => change.Items is null
               ? null
               : SyncMaps.ToItems(change.Items);

    private static string? ValidateNote(NoteChangeData change)
    {
        if (change.Id == Guid.Empty)
            return "The id is empty.";

        // Only the id and the base revision matter for deletes
        if (change.Deleted)
            return null;

        if (!IsLength(change.Title, 0, MaxTitleLength))
            return $"The title must be at most {MaxTitleLength} characters long.";

        if (!IsSortKey(change.SortKey))
            return $"The sort key must be 1 to {MaxSortKeyLength} characters of [0-9A-Za-z].";

        return change.Type switch
        {
            NoteType.Text when change.Items is not null                 => "Text notes have no checklist items.",
            NoteType.Text when !IsLength(change.Text, 0, MaxTextLength) => $"The text must be at most {MaxTextLength} characters long.",
            NoteType.Text                                               => null,
            NoteType.Checklist when change.Text is not null             => "Checklists have no text.",
            NoteType.Checklist when change.Items is null                => "Checklists need their items.",
            NoteType.Checklist                                          => ValidateChecklist(change.Items),
            _                                                           => "The note type is unknown."
        };
    }

    /// <summary>
    ///     Checks the checklist limits: entry count, depth, text length, and ids that are unique within the note.
    /// </summary>
    private static string? ValidateChecklist(IReadOnlyList<ChecklistItemData?> items)
    {
        var ids   = new HashSet<Guid>();
        var stack = new Stack<(IReadOnlyList<ChecklistItemData?>? Items, int Depth)>();
        stack.Push((items, 1));

        while (stack.TryPop(out var level))
        {
            if (level.Items is null)
                return "A checklist entry has no children list.";

            foreach (var item in level.Items)
            {
                if (item is null)
                    return "A checklist entry is null.";

                if (level.Depth > MaxChecklistDepth)
                    return $"Checklists can be at most {MaxChecklistDepth} levels deep.";

                if (item.Id == Guid.Empty || !ids.Add(item.Id))
                    return "Checklist entry ids must be unique and not empty.";

                if (ids.Count > MaxChecklistItems)
                    return $"A checklist can have at most {MaxChecklistItems} entries.";

                if (!IsLength(item.Text, 0, MaxItemTextLength))
                    return $"Checklist entries must be at most {MaxItemTextLength} characters long.";

                stack.Push((item.Children, level.Depth + 1));
            }
        }

        return null;
    }

    private static bool IsLength(string? value, int min, int max)
        => value is not null && value.Length >= min && value.Length <= max;

    private static bool IsSortKey(string? key)
        => key is { Length: > 0 and <= MaxSortKeyLength } && key.All(char.IsAsciiLetterOrDigit);

    private static NoteSyncResultData NoteResult(Guid id, SyncResultStatus status, NoteDbo? note)
        => new()
        {
            Id     = id,
            Status = status,
            Note = note is null
                       ? null
                       : SyncMaps.ToData(note)
        };

    private static NoteSyncResultData NoteRejected(Guid id, string error, string? message = null)
        => new()
        {
            Id      = id,
            Status  = SyncResultStatus.Rejected,
            Error   = error,
            Message = message
        };

    private NoteSyncResultData LogRejected(NoteSyncResultData result, uint userId, string kind)
    {
        logger.LogWarning("Rejected a {Kind} change of user {UserId}: {Id} {Error} {Message}",
                          kind,
                          userId,
                          result.Id,
                          result.Error,
                          result.Message);

        return result;
    }
    #endregion
}