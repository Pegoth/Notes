using Microsoft.EntityFrameworkCore;
using Notes.API.Interfaces;
using Notes.API.Models.Connections;
using Notes.API.Models.Requests.Sync.Sub;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Models.Responses.Sync;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     What the tools of AI apps share: the connection's access, reading notes and groups through it, and saving through sync, which keeps the validation, the revisions and the
///     history in one place. Whatever the connection may not read looks like it doesn't exist.
/// </summary>
public class ConnectorStore(NotesDbContext db, ISyncService sync, IHttpContextAccessor httpContextAccessor)
{
    /// <summary>
    ///     Stands for the notes without a group where a tool takes a group.
    /// </summary>
    public const string NoGroup = "none";

    private const int MaxAttempts = 3;

    public const string ReadOnlyNote = "Another user shared this note with the user as read-only, so its title and content can't be changed. It can be moved, pinned and deleted.";

    private const string Disconnected = "This app was disconnected from Notes.";

    private ConnectorAccess? _access;

    /// <summary>
    ///     The calling connection's access, read once per request.
    /// </summary>
    public async Task<ConnectorAccess> GetAccess(CancellationToken cancellationToken)
    {
        if (_access is not null)
            return _access;

        var user      = httpContextAccessor.HttpContext?.User;
        var userId    = user?.GetUserId();
        var sessionId = user?.GetSessionId();

        var connection = await db.Connections
                                 .Include(c => c.Groups)
                                 .AsSingleQuery()
                                 .FirstOrDefaultAsync(c => c.SessionId == sessionId && c.Session!.UserId == userId, cancellationToken);

        return userId is null || connection is null
                   ? throw new ConnectorException(Disconnected)
                   : _access = new(userId.Value, connection);
    }

    /// <summary>
    ///     Repeats a change that returns null when its note or group changed between reading and saving it.
    /// </summary>
    public static async Task<T> Retry<T>(Func<Task<T?>> change) where T : class
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
            if (await change() is {} result)
                return result;

        throw new ConnectorException("Another device keeps changing this at the same time. Try again in a moment.");
    }

    /// <summary>
    ///     Saves changes of groups and notes together. The caller checks the access and the results.
    /// </summary>
    public async Task<SyncPushResponse> Push(GroupChangeData[] groups, NoteChangeData[] notes, CancellationToken cancellationToken)
    {
        var access = await GetAccess(cancellationToken);

        // Sync tracks the rows it reads, and a second push would find those instead of the current ones
        db.ChangeTracker.Clear();
        var response = await sync.Push(access.UserId,
                                       access.SessionId,
                                       new()
                                       {
                                           Groups     = groups,
                                           Notes      = notes,
                                           Dashboards = []
                                       },
                                       cancellationToken);

        db.ChangeTracker.Clear();
        return response ?? throw new ConnectorException(Disconnected);
    }

    #region Notes
    /// <summary>
    ///     A live note with its entries.
    /// </summary>
    /// <param name="id">The note's id.</param>
    /// <param name="write">Whether the note is about to be changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<NoteDbo> GetNote(Guid id, bool write, CancellationToken cancellationToken)
    {
        var access = await GetAccess(cancellationToken);

        // One query, so the entries match the revision
        var note = await db.Notes
                           .Include(n => n.Entries)
                           .Include(n => n.ReceivedShare!)
                           .ThenInclude(s => s.Owner)
                           .AsSingleQuery()
                           .FirstOrDefaultAsync(n => n.Id == id && n.UserId == access.UserId && n.DeletedAt == null, cancellationToken);

        if (note is null || !access.CanRead(note.GroupId))
            throw new ConnectorException("There is no note with this id.");

        if (write && !access.CanWrite(note.GroupId))
            throw new ConnectorException(note.GroupId is null
                                             ? "This connection may only read the notes without a group."
                                             : "This connection may only read the notes of this group.");

        return note;
    }

    /// <summary>
    ///     The live notes the connection may read, with their entries, in the app's order.
    /// </summary>
    public async Task<List<NoteDbo>> GetNotes(CancellationToken cancellationToken)
    {
        var access = await GetAccess(cancellationToken);
        var notes = await db.Notes
                            .Where(n => n.UserId == access.UserId && n.DeletedAt == null)
                            .Include(n => n.Entries)
                            .Include(n => n.ReceivedShare!)
                            .ThenInclude(s => s.Owner)
                            .AsSingleQuery()
                            .ToListAsync(cancellationToken);

        return notes.Where(n => access.CanRead(n.GroupId))
                    .OrderByDescending(n => n.Pinned)
                    .ThenBy(n => n.SortKey, StringComparer.Ordinal)
                    .ThenBy(n => n.Id)
                    .ToList();
    }

    /// <summary>
    ///     The ids and sort keys of every live pinned or other note in order, also of those the connection may not read: a moved note must not tie with one.
    /// </summary>
    public async Task<List<(Guid Id, string SortKey)>> GetNoteOrder(bool pinned, CancellationToken cancellationToken)
    {
        var access = await GetAccess(cancellationToken);
        var notes = await db.Notes
                            .Where(n => n.UserId == access.UserId && n.DeletedAt == null && n.Pinned == pinned)
                            .Select(n => new
                             {
                                 n.Id,
                                 n.SortKey
                             })
                            .ToListAsync(cancellationToken);

        return notes.OrderBy(n => n.SortKey, StringComparer.Ordinal).ThenBy(n => n.Id).Select(n => (n.Id, n.SortKey)).ToList();
    }

    /// <summary>
    ///     Whether other people see the changes of a note from <see cref="GetNote" />.
    /// </summary>
    public async Task<bool> IsSharedWithOthers(NoteDbo note, CancellationToken cancellationToken)
        => note.ReceivedShare is {} received
               ? received.State is ShareState.Accepted
               : await db.Shares.AnyAsync(s => s.NoteId == note.Id, cancellationToken) || await db.ShareLinks.AnyAsync(l => l.NoteId == note.Id, cancellationToken);

    /// <summary>
    ///     Refuses a new title or content for a note that the user may only read. Sync would answer with a conflict, which says less.
    /// </summary>
    public static void CheckContent(NoteDbo note, NoteChangeData change)
    {
        if (note.ReceivedShare is { CanEdit: false } && !change.Deleted && NoteContent.HasChanged(note, change))
            throw new ConnectorException(ReadOnlyNote);
    }

    /// <summary>
    ///     Saves a change of a note that the caller just read, or a new note.
    /// </summary>
    /// <returns>The saved note, or null when the note changed meanwhile.</returns>
    public async Task<NoteData?> TryPushNote(NoteChangeData change, CancellationToken cancellationToken)
    {
        var result = (await Push([], [change], cancellationToken)).Notes[0];
        return result.Status switch
        {
            SyncResultStatus.Applied  => result.Note,
            SyncResultStatus.Conflict => null,
            _                         => throw new ConnectorException(result.Message ?? "The change is invalid.")
        };
    }

    /// <summary>
    ///     Changes a live note, again from its new state when another device changed it meanwhile.
    /// </summary>
    /// <param name="id">The note's id.</param>
    /// <param name="edit">Changes the note's state, which holds a copy of its entries.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<NoteData> EditNote(Guid id, Func<NoteChangeData, Task> edit, CancellationToken cancellationToken)
        => Retry(async () =>
        {
            var note   = await GetNote(id, true, cancellationToken);
            var change = ToChange(note);
            await edit(change);
            CheckContent(note, change);
            return await TryPushNote(change, cancellationToken);
        });

    /// <inheritdoc cref="EditNote(Guid, Func{NoteChangeData, Task}, CancellationToken)" />
    public Task<NoteData> EditNote(Guid id, Action<NoteChangeData> edit, CancellationToken cancellationToken)
        => EditNote(id,
                    change =>
                    {
                        edit(change);
                        return Task.CompletedTask;
                    },
                    cancellationToken);

    /// <summary>
    ///     The state of a note whose <see cref="NoteDbo.Entries" /> are loaded, to change and save.
    /// </summary>
    public static NoteChangeData ToChange(NoteDbo note)
        => new()
        {
            Id           = note.Id,
            BaseRevision = note.Revision,
            Deleted      = false,
            GroupId      = note.GroupId,
            Type         = note.Type,
            Title        = note.Title,
            Text         = note.Text,
            Items        = SyncMaps.ToItemData(note),
            SortKey      = note.SortKey,
            Pinned       = note.Pinned
        };
    #endregion

    #region Groups
    /// <summary>
    ///     Reads the group a tool was given: null for <see cref="NoGroup" />.
    /// </summary>
    public static Guid? ParseGroup(string group)
    {
        if (group.Trim().Equals(NoGroup, StringComparison.OrdinalIgnoreCase))
            return null;

        return Guid.TryParse(group, out var id)
                   ? id
                   : throw new ConnectorException($"A group is given by its id from list_groups, or \"{NoGroup}\" for the notes without a group.");
    }

    /// <summary>
    ///     Every live group of the user in order. Filter them by the access before showing them: the hidden ones are here for placing a group among them.
    /// </summary>
    public async Task<List<GroupDbo>> GetAllGroups(CancellationToken cancellationToken)
    {
        var access = await GetAccess(cancellationToken);
        var groups = await db.Groups.Where(g => g.UserId == access.UserId && g.DeletedAt == null).ToListAsync(cancellationToken);
        return groups.OrderBy(g => g.SortKey, StringComparer.Ordinal).ThenBy(g => g.Id).ToList();
    }

    /// <summary>
    ///     A live group.
    /// </summary>
    /// <param name="id">The group's id.</param>
    /// <param name="write">Whether the group or its notes are about to be changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<GroupDbo> GetGroup(Guid id, bool write, CancellationToken cancellationToken)
    {
        var access = await GetAccess(cancellationToken);
        var group  = await db.Groups.FirstOrDefaultAsync(g => g.Id == id && g.UserId == access.UserId && g.DeletedAt == null, cancellationToken);
        if (group is null || !access.CanRead(id))
            throw new ConnectorException("There is no group with this id.");

        return write && !access.CanWrite(id)
                   ? throw new ConnectorException($"This connection may only read the group \"{group.Name}\".")
                   : group;
    }

    /// <summary>
    ///     Checks that a note may be put in the group, or outside the groups when it is null.
    /// </summary>
    public async Task CheckTarget(Guid? groupId, CancellationToken cancellationToken)
    {
        if (groupId is {} id)
            await GetGroup(id, true, cancellationToken);
        else if (!(await GetAccess(cancellationToken)).CanWrite(null))
            throw new ConnectorException("This connection may not put notes outside the groups. Give the id of a group from list_groups.");
    }

    /// <summary>
    ///     Saves a change of a group that the caller just read, or a new group.
    /// </summary>
    /// <returns>The saved group, or null when the group changed meanwhile.</returns>
    public async Task<GroupData?> TryPushGroup(GroupChangeData change, CancellationToken cancellationToken)
    {
        var result = (await Push([change], [], cancellationToken)).Groups[0];
        return result.Status switch
        {
            SyncResultStatus.Applied  => result.Group,
            SyncResultStatus.Conflict => null,
            _                         => throw new ConnectorException(result.Message ?? "The change is invalid.")
        };
    }

    /// <summary>
    ///     Changes a live group, again from its new state when another device changed it meanwhile.
    /// </summary>
    public Task<GroupData> EditGroup(Guid id, Func<GroupChangeData, Task> edit, CancellationToken cancellationToken)
        => Retry(async () =>
        {
            var group = await GetGroup(id, true, cancellationToken);
            var change = new GroupChangeData
            {
                Id             = group.Id,
                BaseRevision   = group.Revision,
                Deleted        = false,
                Name           = group.Name,
                SortKey        = group.SortKey,
                HiddenFromHome = group.HiddenFromHome
            };

            await edit(change);
            return await TryPushGroup(change, cancellationToken);
        });

    /// <summary>
    ///     A group that the connection may change, as just saved.
    /// </summary>
    public async Task<GroupSummaryData> ToSummary(GroupData group, CancellationToken cancellationToken)
        => new()
        {
            Id             = group.Id,
            Name           = group.Name,
            Notes          = await CountNotes(group.Id, cancellationToken),
            HiddenFromHome = group.HiddenFromHome,
            CanChange      = true
        };

    public Task<int> CountNotes(Guid groupId, CancellationToken cancellationToken)
        => db.Notes.CountAsync(n => n.GroupId == groupId && n.DeletedAt == null, cancellationToken);
    #endregion
}