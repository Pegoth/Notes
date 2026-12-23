using System.Text.Json;
using Notes.API.Models.Responses.History.Sub;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Utils;

/// <summary>
///     Makes the versions' snapshots of notes and groups, compares them, and maps the versions to their DTOs.
/// </summary>
public static class HistoryMaps
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    #region Snapshots
    /// <summary>
    ///     The state of a live note whose <see cref="NoteDbo.Entries" /> are loaded. Take it before a delete clears them: tombstones have no content.
    /// </summary>
    public static NoteSnapshot ToSnapshot(NoteDbo note)
        => new()
        {
            Type    = note.Type,
            Title   = note.Title,
            Text    = note.Text,
            Items   = ToJson(SyncMaps.ToItemData(note)),
            GroupId = note.GroupId,
            SortKey = note.SortKey,
            Pinned  = note.Pinned
        };

    public static GroupSnapshot ToSnapshot(GroupDbo group)
        => new()
        {
            Name           = group.Name,
            HiddenFromHome = group.HiddenFromHome,
            SortKey        = group.SortKey
        };

    /// <summary>
    ///     The note after a change, with its body also when that is only in <see cref="VersionNoteDbo.Before" />. Null for a delete.
    /// </summary>
    public static NoteSnapshot? GetAfter(VersionNoteDbo change)
        => change is { After: { Text: null, Items: null } after, Before: {} before }
               ? new()
               {
                   Type    = after.Type,
                   Title   = after.Title,
                   Text    = before.Text,
                   Items   = before.Items,
                   GroupId = after.GroupId,
                   SortKey = after.SortKey,
                   Pinned  = after.Pinned
               }
               : change.After;

    /// <summary>
    ///     Sets what a version did to a note. The body is stored once when it didn't change. An edit that leaves everything a version holds as it was becomes
    ///     <see cref="VersionChangeKind.Unchanged" />.
    /// </summary>
    /// <param name="change">The version's change of the note.</param>
    /// <param name="kind">What happened to the note.</param>
    /// <param name="before">The note before the version. Null when it was created or restored.</param>
    /// <param name="after">The note now, with its body. Null when it was deleted.</param>
    public static void SetChange(VersionNoteDbo change, VersionChangeKind kind, NoteSnapshot? before, NoteSnapshot? after)
    {
        change.Kind   = kind;
        change.Before = before;
        change.After  = after;
        if (before is null || after is null || !HasSameBody(before, after))
            return;

        after.Text  = null;
        after.Items = null;

        // The order isn't a change that a version is made for
        if (before.Title == after.Title && before.GroupId == after.GroupId && before.Pinned == after.Pinned)
            change.Kind = VersionChangeKind.Unchanged;
    }

    /// <inheritdoc cref="SetChange(VersionNoteDbo, VersionChangeKind, NoteSnapshot, NoteSnapshot)" />
    public static void SetChange(VersionGroupDbo change, VersionChangeKind kind, GroupSnapshot? before, GroupSnapshot? after)
    {
        change.Before = before;
        change.After  = after;
        change.Kind = before is not null && after is not null && before.Name == after.Name && before.HiddenFromHome == after.HiddenFromHome
                          ? VersionChangeKind.Unchanged
                          : kind;
    }

    /// <summary>
    ///     What a change of something the version already changed makes of it: what the version created or restored stays so when it is edited.
    /// </summary>
    public static VersionChangeKind Merge(VersionChangeKind stored, VersionChangeKind kind)
        => kind is VersionChangeKind.Edited && stored is VersionChangeKind.Created or VersionChangeKind.Restored
               ? stored
               : kind;

    /// <summary>
    ///     Whether two snapshots have the same type and body, apart from which entries are collapsed.
    /// </summary>
    private static bool HasSameBody(NoteSnapshot a, NoteSnapshot b)
        => a.Type == b.Type && a.Text == b.Text && (a.Items == b.Items || HasSameEntries(FromJson(a.Items), FromJson(b.Items)));

    private static bool HasSameEntries(List<ChecklistItemData>? a, List<ChecklistItemData>? b)
        => a is not null
        && b is not null
        && a.Count == b.Count
        && a.Zip(b).All(p => p.First.Id == p.Second.Id && p.First.Text == p.Second.Text && p.First.Checked == p.Second.Checked && HasSameEntries(p.First.Children, p.Second.Children));
    #endregion

    #region DTOs
    public static VersionData ToData(VersionDbo version)
        => new()
        {
            Id          = version.Id,
            Revision    = version.Revision,
            SessionKind = version.SessionKind,
            DeviceName  = version.DeviceName,
            UserAgent   = version.UserAgent,
            AuthorName  = version.AuthorName,
            CreatedAt   = version.CreatedAt,
            UpdatedAt   = version.UpdatedAt,
            NoteCount   = version.NoteCount,
            GroupCount  = version.GroupCount
        };

    public static VersionNoteData ToData(VersionNoteDbo change)
        => new()
        {
            Id        = change.Id,
            VersionId = change.VersionId,
            NoteId    = change.NoteId,
            Revision  = change.Revision,
            Kind      = change.Kind,
            Before    = ToData(change.Before),
            After     = ToData(change.After)
        };

    public static VersionGroupData ToData(VersionGroupDbo change)
        => new()
        {
            Id        = change.Id,
            VersionId = change.VersionId,
            GroupId   = change.GroupId,
            Revision  = change.Revision,
            Kind      = change.Kind,
            Before    = ToData(change.Before),
            After     = ToData(change.After)
        };

    public static NoteSnapshotData? ToData(NoteSnapshot? snapshot)
        => snapshot is null
               ? null
               : new()
               {
                   Type    = snapshot.Type,
                   Title   = snapshot.Title,
                   Text    = snapshot.Text,
                   Items   = FromJson(snapshot.Items),
                   GroupId = snapshot.GroupId,
                   SortKey = snapshot.SortKey,
                   Pinned  = snapshot.Pinned
               };

    private static GroupSnapshotData? ToData(GroupSnapshot? snapshot)
        => snapshot is null
               ? null
               : new()
               {
                   Name           = snapshot.Name,
                   HiddenFromHome = snapshot.HiddenFromHome,
                   SortKey        = snapshot.SortKey
               };

    private static string? ToJson(List<ChecklistItemData>? items)
        => items is null
               ? null
               : JsonSerializer.Serialize(items, Json);

    private static List<ChecklistItemData>? FromJson(string? items)
        => items is null
               ? null
               : JsonSerializer.Deserialize<List<ChecklistItemData>>(items, Json);
    #endregion
}