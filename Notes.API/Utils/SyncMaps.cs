using System.Linq.Expressions;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Utils;

/// <summary>
///     Maps groups, notes and checklist trees between the database models and the sync DTOs.
/// </summary>
public static class SyncMaps
{
    private static readonly Func<GroupDbo, GroupData> GroupMap = GetGroupMap().Compile();

    public static Expression<Func<GroupDbo, GroupData>> GetGroupMap()
        => g => new()
        {
            Id             = g.Id,
            Name           = g.Name,
            SortKey        = g.SortKey,
            HiddenFromHome = g.HiddenFromHome,
            Revision       = g.Revision,
            CreatedAt      = g.CreatedAt,
            UpdatedAt      = g.UpdatedAt,
            Deleted        = g.DeletedAt != null
        };

    public static GroupData ToData(GroupDbo group)
        => GroupMap(group);

    /// <summary>
    ///     Maps a dashboard whose <see cref="DashboardDbo.Items" /> are loaded.
    /// </summary>
    public static DashboardData ToData(DashboardDbo dashboard)
        => new()
        {
            Id      = dashboard.Id,
            Name    = dashboard.Name,
            SortKey = dashboard.SortKey,
            Columns = dashboard.Columns,
            Rows    = dashboard.Rows,
            Items = dashboard.Items
                             .OrderBy(i => i.Page)
                             .ThenBy(i => i.NoteId)
                             .Select(i => new DashboardItemData
                              {
                                  Page = i.Page == Guid.Empty
                                             ? null
                                             : i.Page,
                                  NoteId   = i.NoteId,
                                  InDrawer = i.InDrawer,
                                  X        = i.X,
                                  Y        = i.Y,
                                  Width    = i.Width,
                                  Height   = i.Height
                              })
                             .ToList(),
            Revision  = dashboard.Revision,
            CreatedAt = dashboard.CreatedAt,
            UpdatedAt = dashboard.UpdatedAt,
            Deleted   = dashboard.DeletedAt != null
        };

    /// <summary>
    ///     Maps a note whose <see cref="NoteDbo.Entries" /> and sharing (<c>IncludeSharing</c>) are loaded.
    /// </summary>
    public static NoteData ToData(NoteDbo note)
        => new()
        {
            Id        = note.Id,
            GroupId   = note.GroupId,
            Type      = note.Type,
            Title     = note.Title,
            Text      = note.Text,
            Items     = ToItemData(note),
            SortKey   = note.SortKey,
            Pinned    = note.Pinned,
            Revision  = note.Revision,
            CreatedAt = note.CreatedAt,
            UpdatedAt = note.UpdatedAt,
            Deleted   = note.DeletedAt != null,
            SharedBy = note is { DeletedAt: null, ReceivedShare: {} received }
                           ? new()
                           {
                               UserName = received.Owner?.UserName ?? received.OwnerName,
                               CanEdit  = received.CanEdit,
                               Ended    = received.State is ShareState.Ended
                           }
                           : null,
            Sharing = note.DeletedAt is null
                          ? GetSharing(note)
                          : null
        };

    private static NoteSharing? GetSharing(NoteDbo note)
    {
        if (note.ShareLinks.Any(l => l.IsPublic))
            return NoteSharing.Public;

        return note.Shares.Count > 0 || note.ShareLinks.Count > 0
                   ? NoteSharing.People
                   : null;
    }

    /// <summary>
    ///     The checklist tree of a note whose <see cref="NoteDbo.Entries" /> are loaded. Null for text notes and tombstones.
    /// </summary>
    public static List<ChecklistItemData>? ToItemData(NoteDbo note)
        => note.Type is NoteType.Checklist && note.DeletedAt is null
               ? ToItemTree(note.Entries.ToLookup(e => e.ParentId), null)
               : null;

    /// <summary>
    ///     Flattens a validated checklist tree into the entry rows of a note, parents before their children.
    /// </summary>
    public static List<NoteEntryDbo> ToEntries(Guid noteId, IReadOnlyList<ChecklistItemData> items)
    {
        var entries = new List<NoteEntryDbo>();
        AddEntries(entries, noteId, null, items);
        return entries;
    }

    private static List<ChecklistItemData> ToItemTree(ILookup<Guid?, NoteEntryDbo> children, Guid? parentId)
        =>
        [
            .. children[parentId]
              .OrderBy(e => e.Position)
              .Select(e => new ChecklistItemData
               {
                   Id        = e.Id,
                   Text      = e.Text,
                   Checked   = e.Checked,
                   Collapsed = e.Collapsed,
                   Children  = ToItemTree(children, e.Id)
               })
        ];

    private static void AddEntries(List<NoteEntryDbo> entries, Guid noteId, Guid? parentId, IReadOnlyList<ChecklistItemData> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            entries.Add(new()
            {
                NoteId    = noteId,
                Id        = item.Id,
                ParentId  = parentId,
                Position  = i,
                Text      = item.Text,
                Checked   = item.Checked,
                Collapsed = item.Collapsed
            });

            AddEntries(entries, noteId, item.Id, item.Children);
        }
    }
}