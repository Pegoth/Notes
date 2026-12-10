using System.Linq.Expressions;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models;

namespace Notes.API.Utils;

/// <summary>
///     Maps groups, notes and checklist trees between the database models and the sync DTOs.
/// </summary>
public static class SyncMaps
{
    private static readonly Func<GroupDbo, GroupData> GroupMap = GetGroupMap().Compile();
    private static readonly Func<NoteDbo, NoteData>   NoteMap  = GetNoteMap().Compile();

    public static Expression<Func<GroupDbo, GroupData>> GetGroupMap()
        => g => new()
        {
            Id        = g.Id,
            Name      = g.Name,
            Revision  = g.Revision,
            CreatedAt = g.CreatedAt,
            UpdatedAt = g.UpdatedAt,
            Deleted   = g.DeletedAt != null
        };

    public static Expression<Func<NoteDbo, NoteData>> GetNoteMap()
        => n => new()
        {
            Id        = n.Id,
            GroupId   = n.GroupId,
            Type      = n.Type,
            Title     = n.Title,
            Text      = n.Text,
            Items     = ToItemData(n.Items),
            SortKey   = n.SortKey,
            Revision  = n.Revision,
            CreatedAt = n.CreatedAt,
            UpdatedAt = n.UpdatedAt,
            Deleted   = n.DeletedAt != null
        };

    public static GroupData ToData(GroupDbo group)
        => GroupMap(group);

    public static NoteData ToData(NoteDbo note)
        => NoteMap(note);

    public static List<ChecklistItemData>? ToItemData(List<ChecklistItem>? items)
        => items is null
               ? null
               : ToItemTree(items);

    /// <summary>
    ///     Copies a validated checklist tree into the database model.
    /// </summary>
    public static List<ChecklistItem> ToItems(List<ChecklistItemData> items)
        =>
        [
            .. items.Select(i => new ChecklistItem
            {
                Id        = i.Id,
                Text      = i.Text,
                Checked   = i.Checked,
                Collapsed = i.Collapsed,
                Children  = ToItems(i.Children)
            })
        ];

    private static List<ChecklistItemData> ToItemTree(List<ChecklistItem> items)
        =>
        [
            .. items.Select(i => new ChecklistItemData
            {
                Id        = i.Id,
                Text      = i.Text,
                Checked   = i.Checked,
                Collapsed = i.Collapsed,
                Children  = ToItemTree(i.Children)
            })
        ];
}