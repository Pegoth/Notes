using System.Text;
using Notes.API.Models.Connections;
using Notes.API.Models.Requests.Mcp.Sub;
using Notes.API.Models.Responses.Sync.Sub;

namespace Notes.API.Utils;

/// <summary>
///     Edits of a checklist tree that the caller owns: they change it in place. Sync checks the limits when the tree is saved.
/// </summary>
public static class ChecklistEdits
{
    /// <summary>
    ///     The entries with their depth, parents before their children.
    /// </summary>
    public static IEnumerable<(ChecklistItemData Item, int Depth)> Flatten(IEnumerable<ChecklistItemData> items, int depth = 0)
    {
        foreach (var item in items)
        {
            yield return (item, depth);

            foreach (var child in Flatten(item.Children, depth + 1))
                yield return child;
        }
    }

    /// <summary>
    ///     The entries as lines, indented by their depth.
    /// </summary>
    public static string ToText(IEnumerable<ChecklistItemData> items, int maxLength)
    {
        var text = new StringBuilder();
        foreach (var (item, depth) in Flatten(items))
        {
            if (text.Length >= maxLength)
                break;

            if (text.Length > 0)
                text.Append('\n');

            text.Append(' ', depth * 2)
                .Append(item.Checked
                            ? "[x] "
                            : "[ ] ")
                .Append(item.Text);
        }

        return text.ToString();
    }

    /// <summary>
    ///     Makes a tree with new ids from a flat list.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <param name="ids">The new ids in the order of <paramref name="entries" />.</param>
    public static List<ChecklistItemData> Build(IReadOnlyList<NewEntryData> entries, out Guid[] ids)
    {
        if (entries.ContainsNull())
            throw new ConnectorException("An entry is null.");

        // The open list of each depth
        var levels = new List<List<ChecklistItemData>> { new() };
        ids = new Guid[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (entry.Depth < 0 || entry.Depth >= levels.Count)
                throw new ConnectorException($"Entry {i + 1} has depth {entry.Depth}, but it can be at most one deeper than the entry before it, and the first one is 0.");

            var item = new ChecklistItemData
            {
                Id        = ids[i] = Guid.CreateVersion7(),
                Text      = CleanText(entry.Text),
                Checked   = entry.Checked,
                Collapsed = false,
                Children  = []
            };

            levels[entry.Depth].Add(item);
            levels.RemoveRange(entry.Depth + 1, levels.Count - entry.Depth - 1);
            levels.Add(item.Children);
        }

        return levels[0];
    }

    /// <summary>
    ///     Finds an entry and the list it is in.
    /// </summary>
    public static (List<ChecklistItemData> Siblings, int Index) Find(List<ChecklistItemData> items, Guid id)
        => TryFind(items, id) ?? throw new ConnectorException($"The checklist has no entry {id}. Read the note again: the entry may have been removed.");

    /// <summary>
    ///     Puts entries at a place.
    /// </summary>
    public static void Insert(List<ChecklistItemData> items, IReadOnlyList<ChecklistItemData> entries, EntryPlace place)
    {
        switch (place)
        {
            case { BeforeEntryId: null, AfterEntryId: null, ParentEntryId: null }:
                items.AddRange(entries);
                break;
            case { BeforeEntryId: { } beforeId, AfterEntryId: null, ParentEntryId: null }:
            {
                var (siblings, index) = Find(items, beforeId);
                siblings.InsertRange(index, entries);
                break;
            }
            case { BeforeEntryId: null, AfterEntryId: { } afterId, ParentEntryId: null }:
            {
                var (siblings, index) = Find(items, afterId);
                siblings.InsertRange(index + 1, entries);
                break;
            }
            case { BeforeEntryId: null, AfterEntryId: null, ParentEntryId: { } parentId }:
            {
                var (siblings, index) = Find(items, parentId);
                siblings[index].Children.AddRange(entries);
                break;
            }
            default:
                throw new ConnectorException("Give only one of beforeEntryId, afterEntryId and parentEntryId.");
        }
    }

    /// <summary>
    ///     Moves an entry with its sub-entries.
    /// </summary>
    public static void Move(List<ChecklistItemData> items, Guid id, EntryPlace place)
    {
        var (siblings, index) = Find(items, id);
        var entry = siblings[index];
        if ((place.BeforeEntryId ?? place.AfterEntryId ?? place.ParentEntryId) is { } targetId && TryFind([entry], targetId) is not null)
            throw new ConnectorException("An entry can't be moved next to itself or into its own sub-entries.");

        siblings.RemoveAt(index);
        Insert(items, [entry], place);
    }

    /// <summary>
    ///     Removes entries with their sub-entries.
    /// </summary>
    public static void Remove(List<ChecklistItemData> items, IReadOnlyCollection<Guid> ids)
    {
        // Every id must exist, but one may be a sub-entry of another
        foreach (var id in ids)
            Find(items, id);

        foreach (var id in ids)
            if (TryFind(items, id) is var (siblings, index))
                siblings.RemoveAt(index);
    }

    /// <summary>
    ///     Ticks or unticks an entry with its sub-entries, as the app does.
    /// </summary>
    public static void SetChecked(List<ChecklistItemData> items, Guid id, bool isChecked)
    {
        var (siblings, index) = Find(items, id);
        foreach (var (item, _) in Flatten([siblings[index]]))
            item.Checked = isChecked;
    }

    /// <summary>
    ///     Line breaks as the app writes them.
    /// </summary>
    public static string CleanText(string? text)
        => (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    private static (List<ChecklistItemData> Siblings, int Index)? TryFind(List<ChecklistItemData> items, Guid id)
    {
        var index = items.FindIndex(i => i.Id == id);
        if (index >= 0)
            return (items, index);

        foreach (var item in items)
            if (TryFind(item.Children, id) is { } found)
                return found;

        return null;
    }
}
