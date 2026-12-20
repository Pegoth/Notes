using Microsoft.EntityFrameworkCore;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Utils;

/// <summary>
///     Moves the history of 1.10 and older, snapshots of single notes in the table <c>NoteVersions</c>, into versions with their changes, then drops the table. It runs
///     at the first start after the migration that added the new tables.
/// </summary>
public static class HistoryConversion
{
    /// <returns>The number of versions made, or null when the history is converted already.</returns>
    public static async Task<int?> RunAsync(NotesDbContext db, TimeSpan mergeWindow, CancellationToken cancellationToken = default)
    {
        // All or nothing: a start that fails in between converts again
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var exists = await db.Database
                             .SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM sqlite_master WHERE type = 'table' AND name = 'NoteVersions'""")
                             .SingleAsync(cancellationToken)
                   > 0;

        if (!exists)
            return null;

        var count = 0;
        var users = await db.Users
                            .Select(u => new
                             {
                                 u.Id,
                                 u.HistoryFloor
                             })
                            .ToListAsync(cancellationToken);

        foreach (var user in users)
        {
            var rows = await db.Database
                               .SqlQuery<NoteVersionRow>($"""SELECT * FROM "NoteVersions" WHERE "UserId" = {user.Id}""")
                               .OrderBy(r => r.Id)
                               .ToListAsync(cancellationToken);

            var versions = Convert(rows, user.HistoryFloor, mergeWindow);
            db.Versions.AddRange(versions);
            await db.SaveChangesAsync(cancellationToken);
            db.ChangeTracker.Clear();
            count += versions.Count;
        }

        // The new versions have new ids
        await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.HistoryFloor, 0), cancellationToken);
        await db.Database.ExecuteSqlAsync($"""DROP TABLE "NoteVersions" """, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    /// <summary>
    ///     Groups the rows as the timeline did: those of one session while each was started within the merge window of the previous one's end.
    /// </summary>
    private static List<VersionDbo> Convert(List<NoteVersionRow> rows, long floor, TimeSpan mergeWindow)
    {
        var             versions = new List<VersionDbo>();
        var             latest   = new Dictionary<Guid, NoteVersionRow>();
        NoteVersionRow? last     = null;
        VersionDbo?     version  = null;
        foreach (var row in rows)
        {
            latest.TryGetValue(row.NoteId, out var previous);
            latest[row.NoteId] = row;

            // Only there to compare the note's next change with, as the notes from before the history and the rows kept beyond the limit. So is an edit without an older
            // row: nobody knows what it changed
            if (row.Kind is RowKind.Imported || row.Id < floor || row.Kind is RowKind.Edited && previous is null or { Kind: RowKind.Deleted })
                continue;

            var change = version?.Notes.FirstOrDefault(c => c.NoteId == row.NoteId);
            if (version is null
             || last is null
             || !IsSameSession(last, row)
             || row.CreatedAt - last.UpdatedAt > mergeWindow
             || change is not null && (row.Kind is RowKind.Deleted || change.Kind is VersionChangeKind.Deleted))
            {
                version = new()
                {
                    UserId      = row.UserId,
                    SessionId   = row.SessionId,
                    SessionKind = row.SessionKind,
                    DeviceName  = row.DeviceName,
                    UserAgent   = row.UserAgent,
                    CreatedAt   = row.CreatedAt,
                    UpdatedAt   = row.UpdatedAt
                };

                change = null;
                versions.Add(version);
            }

            last = row;
            if (row.UpdatedAt > version.UpdatedAt)
                version.UpdatedAt = row.UpdatedAt;

            var kind = (VersionChangeKind) row.Kind;
            if (change is null)
                version.Notes.Add(change = new() { NoteId = row.NoteId });
            else
                kind = HistoryMaps.Merge(change.Kind, kind);

            var before = kind switch
            {
                VersionChangeKind.Edited => WithPlace(change.Before ?? ToSnapshot(previous!), row),

                // The row of a delete holds the note from before it
                VersionChangeKind.Deleted => ToSnapshot(row),
                _                         => null
            };

            HistoryMaps.SetChange(change,
                                  kind,
                                  before,
                                  kind is VersionChangeKind.Deleted
                                      ? null
                                      : ToSnapshot(row));

            change.Revision  = row.Revision;
            version.Revision = Math.Max(version.Revision, row.Revision);
        }

        foreach (var made in versions)
        {
            // Edits that were taken back
            foreach (var change in made.Notes.Where(c => c.Kind is VersionChangeKind.Unchanged).ToList())
                made.Notes.Remove(change);

            made.NoteCount = made.Notes.Count;
        }

        versions.RemoveAll(v => v.NoteCount == 0);
        return versions;
    }

    /// <summary>
    ///     Moves and pins made no version, so when they happened isn't known: an edit doesn't show them.
    /// </summary>
    private static NoteSnapshot WithPlace(NoteSnapshot snapshot, NoteVersionRow row)
        => new()
        {
            Type    = snapshot.Type,
            Title   = snapshot.Title,
            Text    = snapshot.Text,
            Items   = snapshot.Items,
            GroupId = row.GroupId,
            SortKey = row.SortKey,
            Pinned  = row.Pinned
        };

    private static NoteSnapshot ToSnapshot(NoteVersionRow row)
        => new()
        {
            Type    = row.Type,
            Title   = row.Title,
            Text    = row.Text,
            Items   = row.Items,
            GroupId = row.GroupId,
            SortKey = row.SortKey,
            Pinned  = row.Pinned
        };

    /// <summary>
    ///     A session that is gone is told by its device, which also joins what a logout had taken apart.
    /// </summary>
    private static bool IsSameSession(NoteVersionRow a, NoteVersionRow b)
        => a.SessionId == b.SessionId && (a.SessionId is not null || a.SessionKind == b.SessionKind && a.DeviceName == b.DeviceName && a.UserAgent == b.UserAgent);

    /// <summary>
    ///     A row of <c>NoteVersions</c>.
    /// </summary>
    private sealed class NoteVersionRow
    {
        public long Id { get; set; }

        public uint UserId { get; set; }

        public Guid NoteId { get; set; }

        public long Revision { get; set; }

        public RowKind Kind { get; set; }

        public uint? SessionId { get; set; }

        public SessionKind? SessionKind { get; set; }

        public string? DeviceName { get; set; }

        public string? UserAgent { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }

        public NoteType Type { get; set; }

        public required string Title { get; set; }

        public string? Text { get; set; }

        public string? Items { get; set; }

        public Guid? GroupId { get; set; }

        public required string SortKey { get; set; }

        public bool Pinned { get; set; }
    }

    /// <summary>
    ///     The first four are those of <see cref="VersionChangeKind" />.
    /// </summary>
    private enum RowKind
    {
        Created  = VersionChangeKind.Created,
        Edited   = VersionChangeKind.Edited,
        Deleted  = VersionChangeKind.Deleted,
        Restored = VersionChangeKind.Restored,

        /// <summary>
        ///     The note as it was when the history started.
        /// </summary>
        Imported = 4
    }
}