using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Requests.Sync;
using Notes.API.Models.Requests.Sync.Sub;
using Notes.API.Models.Responses.Sync;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

public class SyncService
(
    NotesDbContext                 db,
    NoticeService                  notices,
    TimeProvider                   time,
    ISyncNotifier                  notifier,
    IOptionsMonitor<SyncConfig>    syncConfig,
    IOptionsMonitor<HistoryConfig> historyConfig,
    ILogger<SyncService>           logger
) : ISyncService
{
    public const int DefaultSendAfterMilliseconds = 1500;
    public const int DefaultMergeWithinMinutes    = 10;

    public async Task<SyncPullResponse?> Pull(uint userId, uint sessionId, long since, CancellationToken cancellationToken)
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

        var groups     = db.Groups.Where(g => g.UserId == userId);
        var notes      = db.Notes.Where(n => n.UserId == userId);
        var dashboards = db.Dashboards.Where(d => d.UserId == userId);
        if (full)
        {
            groups     = groups.Where(g => g.DeletedAt == null);
            notes      = notes.Where(n => n.DeletedAt == null);
            dashboards = dashboards.Where(d => d.DeletedAt == null);
        }
        else
        {
            groups     = groups.Where(g => g.Revision > since);
            notes      = notes.Where(n => n.Revision > since);
            dashboards = dashboards.Where(d => d.Revision > since);
        }

        // Split queries load the entries and items in a second query of the same snapshot
        var noteRows      = await notes.Include(n => n.Entries).OrderBy(n => n.Revision).ToListAsync(cancellationToken);
        var dashboardRows = await dashboards.Include(d => d.Items).OrderBy(d => d.Revision).ToListAsync(cancellationToken);

        var response = new SyncPullResponse
        {
            Cursor                = user.SyncRevision,
            Full                  = full,
            Groups                = await groups.OrderBy(g => g.Revision).Select(SyncMaps.GetGroupMap()).ToArrayAsync(cancellationToken),
            Notes                 = noteRows.Select(SyncMaps.ToData).ToArray(),
            Dashboards            = dashboardRows.Select(SyncMaps.ToData).ToArray(),
            Notices               = await notices.Get(userId, sessionId, cancellationToken),
            SendAfterMilliseconds = syncConfig.CurrentValue.SendAfterMilliseconds ?? DefaultSendAfterMilliseconds
        };

        activity?.SetTag("user.id", userId);
        activity?.SetTag("full", full);
        activity?.SetTag("groups", response.Groups.Length);
        activity?.SetTag("notes", response.Notes.Length);
        activity?.SetTag("dashboards", response.Dashboards.Length);
        logger.LogDebug("User {UserId} pulled {Groups} groups, {Notes} notes and {Dashboards} dashboards since {Since} (full: {Full}, cursor: {Cursor}).",
                        userId,
                        response.Groups.Length,
                        response.Notes.Length,
                        response.Dashboards.Length,
                        since,
                        full,
                        response.Cursor);

        return response;
    }

    public async Task<SyncPushResponse?> Push(uint userId, uint sessionId, SyncPushRequest request, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("sync.push");

        // Immediate transaction, so pushes run one at a time and every push gets its own revision
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return null;

        // Read inside the transaction, so a session revoked meanwhile isn't referenced by a new version
        var session = await db.Sessions
                              .Where(s => s.Id == sessionId && s.UserId == userId)
                              .Select(s => new PushSession(s.Id, s.Kind, s.DeviceName, s.UserAgent))
                              .FirstOrDefaultAsync(cancellationToken);

        var push = new PushState(user, time.GetUtcNow().UtcDateTime, session);
        await FindVersion(push, request, cancellationToken);

        // Saved in between, so the notes see the groups of this push
        var groups = await PushGroups(push, request.Groups, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        // Saved in between, so the dashboards see the notes of this push
        var notes = await PushNotes(push, request.Notes, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var dashboards = await PushDashboards(push, request.Dashboards, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        if (push.NewRevision is not null)
            notifier.Notify(userId);

        var conflicts = groups.Count(r => r.Status is SyncResultStatus.Conflict)
                      + notes.Count(r => r.Status is SyncResultStatus.Conflict)
                      + dashboards.Count(r => r.Status is SyncResultStatus.Conflict);

        var rejected = groups.Count(r => r.Status is SyncResultStatus.Rejected)
                     + notes.Count(r => r.Status is SyncResultStatus.Rejected)
                     + dashboards.Count(r => r.Status is SyncResultStatus.Rejected);

        activity?.SetTag("user.id", userId);
        activity?.SetTag("groups", groups.Length);
        activity?.SetTag("notes", notes.Length);
        activity?.SetTag("dashboards", dashboards.Length);
        activity?.SetTag("conflicts", conflicts);
        activity?.SetTag("rejected", rejected);
        activity?.SetTag("revision", push.NewRevision);
        logger.LogInformation("User {UserId} pushed {Groups} group, {Notes} note and {Dashboards} dashboard changes: {Conflicts} conflicts, {Rejected} rejected, revision {Revision}.",
                              userId,
                              groups.Length,
                              notes.Length,
                              dashboards.Length,
                              conflicts,
                              rejected,
                              user.SyncRevision);

        return new()
        {
            Groups     = groups,
            Notes      = notes,
            Dashboards = dashboards
        };
    }

    public Task<long?> GetRevision(uint userId, uint sessionId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return db.Sessions
                 .Where(s => s.Id == sessionId && s.UserId == userId && s.EraseRequestedAt == null && s.ExpiresAt > now)
                 .Select(s => (long?) s.User!.SyncRevision)
                 .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    ///     What one push shares between its changes.
    /// </summary>
    private sealed class PushState(UserDbo user, DateTime now, PushSession? session)
    {
        public uint UserId => user.Id;

        public DateTime Now => now;

        /// <summary>
        ///     The pushing session, or null when it was revoked meanwhile.
        /// </summary>
        public PushSession? Session => session;

        /// <summary>
        ///     The version that gets the changes of this push, tracked. Null until the first change when that starts a new one.
        /// </summary>
        public VersionDbo? Version { get; set; }

        /// <summary>
        ///     What <see cref="Version" /> did to the notes of this push, tracked.
        /// </summary>
        public Dictionary<Guid, VersionNoteDbo> NoteChanges { get; } = [];

        /// <summary>
        ///     What <see cref="Version" /> did to the groups of this push, tracked.
        /// </summary>
        public Dictionary<Guid, VersionGroupDbo> GroupChanges { get; } = [];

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

    /// <summary>
    ///     What a version copies from the pushing session.
    /// </summary>
    private sealed record PushSession(uint Id, SessionKind Kind, string? DeviceName, string? UserAgent);

    #region Limits
    public const int MaxChangesPerPush  = 200;
    public const int MaxGroupNameLength = 100;
    public const int MaxTitleLength     = 500;
    public const int MaxTextLength      = 100_000;
    public const int MaxSortKeyLength   = 256;
    public const int MaxChecklistItems  = 2000;
    public const int MaxChecklistDepth  = 8;
    public const int MaxItemTextLength  = 2000;

    public const int MaxDashboardItems      = 10_000;
    public const int MaxDashboardColumns    = 12;
    public const int MaxDashboardRows       = 12;
    public const int MaxDashboardItemY      = 100_000;
    public const int MaxDashboardItemHeight = 100;
    #endregion

    #region Groups
    private async Task<GroupSyncResultData[]> PushGroups(PushState push, GroupChangeData[] changes, CancellationToken cancellationToken)
    {
        var ids = changes.Select(c => c.Id).Distinct().ToList();
        var existing = await db.Groups
                               .AsTracking()
                               .Where(g => ids.Contains(g.Id))
                               .ToDictionaryAsync(g => g.Id, cancellationToken);

        if (push.Version is {} version)
            foreach (var change in await db.VersionGroups.AsTracking().Where(c => c.VersionId == version.Id && ids.Contains(c.GroupId)).ToListAsync(cancellationToken))
                push.GroupChanges[change.GroupId] = change;

        var deletedIds = new List<Guid>();
        var results    = new GroupSyncResultData[changes.Length];
        for (var i = 0; i < changes.Length; i++)
            results[i] = PushGroup(push, changes[i], existing, deletedIds);

        if (deletedIds.Count == 0)
            return results;

        // Deleting a group keeps its notes: they leave the group with the same revision. Their versions need the entries
        var revision = push.GetRevision();
        var orphans = await db.Notes
                              .AsTracking()
                              .Include(n => n.Entries)
                              .Where(n => n.UserId == push.UserId && n.DeletedAt == null && n.GroupId != null && deletedIds.Contains(n.GroupId.Value))
                              .ToListAsync(cancellationToken);

        await LoadNoteChanges(push, orphans.Select(n => n.Id).ToList(), cancellationToken);
        foreach (var note in orphans)
        {
            var before = HistoryMaps.ToSnapshot(note);
            push.MovedNotes.TryAdd(note.Id, note.Revision);
            note.GroupId  = null;
            note.Revision = revision;
            Record(push, note, VersionChangeKind.Edited, before);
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
                Id             = change.Id,
                UserId         = push.UserId,
                Name           = change.Name,
                SortKey        = change.SortKey,
                HiddenFromHome = change.HiddenFromHome,
                Revision       = push.GetRevision(),
                CreatedAt      = push.Now,
                UpdatedAt      = push.Now
            };

            db.Groups.Add(group);
            existing[group.Id] = group;
            Record(push, group, VersionChangeKind.Created, null);
            return GroupResult(change.Id, SyncResultStatus.Applied, group);
        }

        if (change.BaseRevision != group.Revision)
            return GroupResult(change.Id, SyncResultStatus.Conflict, group);

        if (change.Deleted)
        {
            if (group.DeletedAt is null)
            {
                // The version keeps the name the tombstone loses
                Record(push, group, VersionChangeKind.Deleted, HistoryMaps.ToSnapshot(group));

                group.Name      = "";
                group.DeletedAt = push.Now;
                group.UpdatedAt = push.Now;
                group.Revision  = push.GetRevision();
                deletedIds.Add(group.Id);
            }
        }

        // A tombstone comes back when the client saw the delete and still kept its edit
        else if (group.DeletedAt is not null || group.Name != change.Name || group.SortKey != change.SortKey || group.HiddenFromHome != change.HiddenFromHome)
        {
            var before = group.DeletedAt is null
                             ? HistoryMaps.ToSnapshot(group)
                             : null;

            group.Name           = change.Name;
            group.SortKey        = change.SortKey;
            group.HiddenFromHome = change.HiddenFromHome;
            group.DeletedAt      = null;
            group.UpdatedAt      = push.Now;
            group.Revision       = push.GetRevision();

            // The order alone makes no version
            if (before is null)
                Record(push, group, VersionChangeKind.Restored, null);
            else if (before.Name != group.Name || before.HiddenFromHome != group.HiddenFromHome)
                Record(push, group, VersionChangeKind.Edited, before);
        }

        return GroupResult(change.Id, SyncResultStatus.Applied, group);
    }

    private static string? ValidateGroup(GroupChangeData change)
    {
        if (change.Id == Guid.Empty)
            return "The id is empty.";

        // Only the id and the base revision matter for deletes
        if (change.Deleted)
            return null;

        if (!IsGroupName(change.Name))
            return $"The name must be 1 to {MaxGroupNameLength} characters long, not blank and without control characters.";

        return IsSortKey(change.SortKey)
                   ? null
                   : $"The sort key must be 1 to {MaxSortKeyLength} characters of [0-9A-Za-z].";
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

        // The results are built before saving, so the entries must be loaded and kept current
        var existing = await db.Notes
                               .AsTracking()
                               .Include(n => n.Entries)
                               .Where(n => ids.Contains(n.Id))
                               .ToDictionaryAsync(n => n.Id, cancellationToken);

        var groupIds = changes.Select(c => c.GroupId).OfType<Guid>().Distinct().ToList();
        var liveGroupIds = (await db.Groups
                                    .Where(g => g.UserId == push.UserId && g.DeletedAt == null && groupIds.Contains(g.Id))
                                    .Select(g => g.Id)
                                    .ToListAsync(cancellationToken)).ToHashSet();

        await LoadNoteChanges(push, ids, cancellationToken);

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
            Record(push, note, VersionChangeKind.Created, null);
            return NoteResult(change.Id, SyncResultStatus.Applied, note);
        }

        // A note that left a group deleted by this push still matches the revision it had before
        var baseMatches = change.BaseRevision == note.Revision || push.MovedNotes.TryGetValue(note.Id, out var movedFrom) && change.BaseRevision == movedFrom;
        if (!baseMatches)
            return NoteResult(change.Id, SyncResultStatus.Conflict, note);

        if (change.Deleted)
        {
            if (note.DeletedAt is null)
            {
                // The version keeps the content the tombstone loses
                Record(push, note, VersionChangeKind.Deleted, HistoryMaps.ToSnapshot(note));

                note.GroupId   = null;
                note.Title     = "";
                note.Text      = null;
                note.DeletedAt = push.Now;
                note.Entries.Clear();
                note.UpdatedAt = push.Now;
                note.Revision  = push.GetRevision();
            }
        }
        else if (note.DeletedAt is not null)
        {
            SetContent(push, note, change, liveGroupIds);
            Record(push, note, VersionChangeKind.Restored, null);
        }
        else if (HasChanged(note, change, liveGroupIds))
        {
            // The order and collapsing alone make no version
            var before = IsVersionChange(note, change, liveGroupIds)
                             ? HistoryMaps.ToSnapshot(note)
                             : null;

            SetContent(push, note, change, liveGroupIds);
            if (before is not null)
                Record(push, note, VersionChangeKind.Edited, before);
        }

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
        note.SortKey   = change.SortKey;
        note.Pinned    = change.Pinned;
        note.DeletedAt = null;
        note.UpdatedAt = push.Now;
        note.Revision  = push.GetRevision();
        SetEntries(note, change);
    }

    /// <summary>
    ///     Brings the note's entry rows in line with the change: updates the rows that stay, adds the new ones, then removes the rest. Removed rows are orphans of a
    ///     required relationship, so EF deletes them.
    /// </summary>
    private static void SetEntries(NoteDbo note, NoteChangeData change)
    {
        var stored = note.Entries.ToDictionary(e => e.Id);
        foreach (var row in GetEntries(note.Id, change))
        {
            if (!stored.Remove(row.Id, out var entry))
            {
                note.Entries.Add(row);
                continue;
            }

            entry.ParentId  = row.ParentId;
            entry.Position  = row.Position;
            entry.Text      = row.Text;
            entry.Checked   = row.Checked;
            entry.Collapsed = row.Collapsed;
        }

        foreach (var entry in stored.Values)
            note.Entries.Remove(entry);
    }

    private static bool HasChanged(NoteDbo note, NoteChangeData change, HashSet<Guid> liveGroupIds)
        => note.GroupId != GetGroupId(change, liveGroupIds)
        || note.Type != change.Type
        || note.Title != change.Title
        || note.Text != change.Text
        || note.SortKey != change.SortKey
        || note.Pinned != change.Pinned
        || HaveEntriesChanged(note, change, true);

    /// <summary>
    ///     Whether a version is made for the change: for the title, the type, the content except which entries are collapsed, the group and the pin.
    /// </summary>
    private static bool IsVersionChange(NoteDbo note, NoteChangeData change, HashSet<Guid> liveGroupIds)
        => note.GroupId != GetGroupId(change, liveGroupIds)
        || note.Pinned != change.Pinned
        || note.Type != change.Type
        || note.Title != change.Title
        || note.Text != change.Text
        || HaveEntriesChanged(note, change, false);

    /// <summary>
    ///     Compares every field of the rows, so the parent and position also cover the order and the nesting.
    /// </summary>
    private static bool HaveEntriesChanged(NoteDbo note, NoteChangeData change, bool withCollapsed)
    {
        var rows = GetEntries(note.Id, change);
        if (rows.Count != note.Entries.Count)
            return true;

        var stored = note.Entries.ToDictionary(e => e.Id);
        return rows.Any(r => !stored.TryGetValue(r.Id, out var e)
                          || e.ParentId != r.ParentId
                          || e.Position != r.Position
                          || e.Text != r.Text
                          || e.Checked != r.Checked
                          || withCollapsed && e.Collapsed != r.Collapsed);
    }

    /// <summary>
    ///     The change's group, or null when it is missing, deleted or someone else's.
    /// </summary>
    private static Guid? GetGroupId(NoteChangeData change, HashSet<Guid> liveGroupIds)
        => change.GroupId is {} groupId && liveGroupIds.Contains(groupId)
               ? groupId
               : null;

    private static List<NoteEntryDbo> GetEntries(Guid noteId, NoteChangeData change)
        => change.Items is null
               ? []
               : SyncMaps.ToEntries(noteId, change.Items);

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

    #region Dashboards
    /// <summary>
    ///     Dashboards record no history: a layout is like the order of the notes.
    /// </summary>
    private async Task<DashboardSyncResultData[]> PushDashboards(PushState push, DashboardChangeData[] changes, CancellationToken cancellationToken)
    {
        if (changes.Length == 0)
            return [];

        var ids = changes.Select(c => c.Id).Distinct().ToList();

        // The results are built before saving, so the items must be loaded and kept current
        var existing = await db.Dashboards
                               .AsTracking()
                               .Include(d => d.Items)
                               .Where(d => ids.Contains(d.Id))
                               .ToDictionaryAsync(d => d.Id, cancellationToken);

        // Items may name the user's notes and groups, tombstones included, so a layout outlives a delete
        var items   = changes.Where(c => c is { Deleted: false, Items: not null }).SelectMany(c => c.Items).OfType<DashboardItemData>().ToList();
        var noteIds = items.Select(i => i.NoteId).Distinct().ToList();
        var pages   = items.Select(i => i.Page).OfType<Guid>().Distinct().ToList();
        var known = (await db.Notes.Where(n => n.UserId == push.UserId && noteIds.Contains(n.Id)).Select(n => n.Id).ToListAsync(cancellationToken))
                   .Concat(await db.Groups.Where(g => g.UserId == push.UserId && pages.Contains(g.Id)).Select(g => g.Id).ToListAsync(cancellationToken))
                   .ToHashSet();

        var results = new DashboardSyncResultData[changes.Length];
        for (var i = 0; i < changes.Length; i++)
            results[i] = PushDashboard(push, changes[i], existing, known);

        return results;
    }

    private DashboardSyncResultData PushDashboard(PushState push, DashboardChangeData change, Dictionary<Guid, DashboardDbo> existing, HashSet<Guid> known)
    {
        existing.TryGetValue(change.Id, out var dashboard);

        // Never reveal anything about another user's row
        if (dashboard is not null && dashboard.UserId != push.UserId)
            return LogRejected(DashboardRejected(change.Id, ErrorCodes.IdConflict), push.UserId);

        if (ValidateDashboard(change) is {} message)
            return LogRejected(DashboardRejected(change.Id, ErrorCodes.Invalid, message), push.UserId);

        if (dashboard is null)
        {
            // Nothing to delete
            if (change.Deleted)
                return DashboardResult(change.Id, SyncResultStatus.Applied, null);

            // Also recreates a dashboard whose tombstone was purged: edit beats delete
            dashboard = new()
            {
                Id        = change.Id,
                UserId    = push.UserId,
                Name      = change.Name,
                SortKey   = change.SortKey,
                Columns   = change.Columns,
                Rows      = change.Rows,
                Revision  = push.GetRevision(),
                CreatedAt = push.Now,
                UpdatedAt = push.Now
            };

            SetItems(dashboard, GetItems(change, known));
            db.Dashboards.Add(dashboard);
            existing[dashboard.Id] = dashboard;
            return DashboardResult(change.Id, SyncResultStatus.Applied, dashboard);
        }

        if (change.BaseRevision != dashboard.Revision)
            return DashboardResult(change.Id, SyncResultStatus.Conflict, dashboard);

        if (change.Deleted)
        {
            if (dashboard.DeletedAt is null)
            {
                dashboard.Name      = "";
                dashboard.DeletedAt = push.Now;
                dashboard.UpdatedAt = push.Now;
                dashboard.Revision  = push.GetRevision();
                SetItems(dashboard, []);
            }

            return DashboardResult(change.Id, SyncResultStatus.Applied, dashboard);
        }

        // A tombstone comes back when the client saw the delete and still kept its edit
        var rows = GetItems(change, known);
        if (dashboard.DeletedAt is not null
         || dashboard.Name != change.Name
         || dashboard.SortKey != change.SortKey
         || dashboard.Columns != change.Columns
         || dashboard.Rows != change.Rows
         || HaveItemsChanged(dashboard, rows))
        {
            dashboard.Name      = change.Name;
            dashboard.SortKey   = change.SortKey;
            dashboard.Columns   = change.Columns;
            dashboard.Rows      = change.Rows;
            dashboard.DeletedAt = null;
            dashboard.UpdatedAt = push.Now;
            dashboard.Revision  = push.GetRevision();
            SetItems(dashboard, rows);
        }

        return DashboardResult(change.Id, SyncResultStatus.Applied, dashboard);
    }

    private static string? ValidateDashboard(DashboardChangeData change)
    {
        if (change.Id == Guid.Empty)
            return "The id is empty.";

        // Only the id and the base revision matter for deletes
        if (change.Deleted)
            return null;

        if (!IsGroupName(change.Name))
            return $"The name must be 1 to {MaxGroupNameLength} characters long, not blank and without control characters.";

        if (!IsSortKey(change.SortKey))
            return $"The sort key must be 1 to {MaxSortKeyLength} characters of [0-9A-Za-z].";

        if (change.Columns is < 1 or > MaxDashboardColumns || change.Rows is < 1 or > MaxDashboardRows)
            return $"The columns must be 1 to {MaxDashboardColumns} and the rows 1 to {MaxDashboardRows}.";

        if (change.Items is null || change.Items.ContainsNull())
            return "The items or an item is null.";

        if (change.Items.Count > MaxDashboardItems)
            return $"A dashboard can have at most {MaxDashboardItems} items.";

        var seen = new HashSet<(Guid?, Guid)>();
        foreach (var item in change.Items)
        {
            if (item.NoteId == Guid.Empty || item.Page == Guid.Empty)
                return "An item's note or page is empty.";

            if (!seen.Add((item.Page, item.NoteId)))
                return "A note is on the same page more than once.";

            if (item.X < 0 || item.Width < 1 || item.X > change.Columns - item.Width)
                return $"An item must fit in the {change.Columns} columns.";

            if (item.Y is < 0 or > MaxDashboardItemY || item.Height is < 1 or > MaxDashboardItemHeight)
                return $"An item's y must be 0 to {MaxDashboardItemY} and its height 1 to {MaxDashboardItemHeight}.";
        }

        return null;
    }

    /// <summary>
    ///     The item rows of a validated change, without those of notes and groups the user doesn't have.
    /// </summary>
    private static List<DashboardItemDbo> GetItems(DashboardChangeData change, HashSet<Guid> known)
        => change.Items
                 .Where(i => known.Contains(i.NoteId) && (i.Page is not {} page || known.Contains(page)))
                 .Select(i => new DashboardItemDbo
                  {
                      DashboardId = change.Id,
                      Page        = i.Page ?? Guid.Empty,
                      NoteId      = i.NoteId,
                      InDrawer    = i.InDrawer,
                      X           = i.X,
                      Y           = i.Y,
                      Width       = i.Width,
                      Height      = i.Height
                  })
                 .ToList();

    private static bool HaveItemsChanged(DashboardDbo dashboard, List<DashboardItemDbo> rows)
    {
        if (dashboard.Items.Count != rows.Count)
            return true;

        var stored = dashboard.Items.ToDictionary(i => (i.Page, i.NoteId));
        return rows.Any(row => !stored.TryGetValue((row.Page, row.NoteId), out var item)
                            || item.InDrawer != row.InDrawer
                            || item.X != row.X
                            || item.Y != row.Y
                            || item.Width != row.Width
                            || item.Height != row.Height);
    }

    /// <summary>
    ///     Brings the dashboard's item rows in line with the change, as <see cref="SetEntries" /> does for checklist entries.
    /// </summary>
    private static void SetItems(DashboardDbo dashboard, List<DashboardItemDbo> rows)
    {
        var stored = dashboard.Items.ToDictionary(i => (i.Page, i.NoteId));
        foreach (var row in rows)
        {
            if (!stored.Remove((row.Page, row.NoteId), out var item))
            {
                dashboard.Items.Add(row);
                continue;
            }

            item.InDrawer = row.InDrawer;
            item.X        = row.X;
            item.Y        = row.Y;
            item.Width    = row.Width;
            item.Height   = row.Height;
        }

        foreach (var item in stored.Values)
            dashboard.Items.Remove(item);
    }

    private static DashboardSyncResultData DashboardResult(Guid id, SyncResultStatus status, DashboardDbo? dashboard)
        => new()
        {
            Id     = id,
            Status = status,
            Dashboard = dashboard is null
                            ? null
                            : SyncMaps.ToData(dashboard)
        };

    private static DashboardSyncResultData DashboardRejected(Guid id, string error, string? message = null)
        => new()
        {
            Id      = id,
            Status  = SyncResultStatus.Rejected,
            Error   = error,
            Message = message
        };

    private DashboardSyncResultData LogRejected(DashboardSyncResultData result, uint userId)
    {
        logger.LogWarning("Rejected a {Kind} change of user {UserId}: {Id} {Error} {Message}",
                          "dashboard",
                          userId,
                          result.Id,
                          result.Error,
                          result.Message);

        return result;
    }
    #endregion

    #region History
    /// <summary>
    ///     Finds the version that this push continues: the user's newest one, when the same session wrote it within the merge window. Deleting or bringing back something
    ///     it already changed starts a new version, because one change per note couldn't hold both. So does deleting a group with notes it changed: each note's change must
    ///     say that the note was in the group, or restoring the group wouldn't find it.
    /// </summary>
    private async Task FindVersion(PushState push, SyncPushRequest request, CancellationToken cancellationToken)
    {
        var mergeWindow = TimeSpan.FromMinutes(historyConfig.CurrentValue.MergeWithinMinutes ?? DefaultMergeWithinMinutes);
        if (push.Session is null || mergeWindow <= TimeSpan.Zero)
            return;

        var version = await db.Versions
                              .AsTracking()
                              .Where(v => v.UserId == push.UserId)
                              .OrderByDescending(v => v.Id)
                              .FirstOrDefaultAsync(cancellationToken);

        if (version is null || version.SessionId != push.Session.Id || push.Now - version.UpdatedAt > mergeWindow)
            return;

        var groupIds        = request.Groups.Select(c => c.Id).ToList();
        var deletedGroupIds = request.Groups.Where(c => c.Deleted).Select(c => c.Id).ToList();
        var noteIds         = request.Notes.Select(c => c.Id).ToList();
        var deletedNoteIds  = request.Notes.Where(c => c.Deleted).Select(c => c.Id).ToList();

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
    private async Task LoadNoteChanges(PushState push, List<Guid> noteIds, CancellationToken cancellationToken)
    {
        if (push.Version is not {} version)
            return;

        foreach (var change in await db.VersionNotes.AsTracking().Where(c => c.VersionId == version.Id && noteIds.Contains(c.NoteId)).ToListAsync(cancellationToken))
            push.NoteChanges[change.NoteId] = change;
    }

    /// <summary>
    ///     Adds what happened to the note to the push's version.
    /// </summary>
    /// <param name="push">The push.</param>
    /// <param name="note">The note after the change; for a delete, before its content is cleared.</param>
    /// <param name="kind">What happened to it.</param>
    /// <param name="before">The note before the change, or null when it is new or comes back.</param>
    private void Record(PushState push, NoteDbo note, VersionChangeKind kind, NoteSnapshot? before)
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
    private void Record(PushState push, GroupDbo group, VersionChangeKind kind, GroupSnapshot? before)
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
    ///     The version of this push, which its first change creates unless it continues one.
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
                CreatedAt   = push.Now
            };

            db.Versions.Add(push.Version);
        }

        push.Version.UpdatedAt = push.Now;
        push.Version.Revision  = push.GetRevision();
        return push.Version;
    }
    #endregion
}