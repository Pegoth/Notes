using Notes.API.Models.Requests.Sync.Sub;
using Notes.Persistence.Models;

namespace Notes.API.Utils;

/// <summary>
///     Compares and copies what a note says: its type, title, text and entries. That is what people who share a note have in common. The group, the order, the pin and which
///     entries are collapsed are everyone's own.
/// </summary>
public static class NoteContent
{
    /// <summary>
    ///     Whether the change says something else than the note. Their <see cref="NoteDbo.Entries" /> must be loaded.
    /// </summary>
    public static bool HasChanged(NoteDbo note, NoteChangeData change)
        => note.Type != change.Type || note.Title != change.Title || note.Text != change.Text || HaveEntriesChanged(note, change, false);

    /// <summary>
    ///     Compares every field of the rows, so the parent and position also cover the order and the nesting.
    /// </summary>
    public static bool HaveEntriesChanged(NoteDbo note, NoteChangeData change, bool withCollapsed)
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
    ///     Gives the note the entries of the change.
    /// </summary>
    public static void SetEntries(NoteDbo note, NoteChangeData change)
        => SetEntries(note, GetEntries(note.Id, change), true);

    /// <summary>
    ///     Makes a note say the same as another one. The entries it already has stay collapsed or open as they are.
    /// </summary>
    public static void Copy(NoteDbo source, NoteDbo target)
    {
        target.Type  = source.Type;
        target.Title = source.Title;
        target.Text  = source.Text;
        SetEntries(target,
                   source.Entries
                         .Select(e => new NoteEntryDbo
                          {
                              NoteId    = target.Id,
                              Id        = e.Id,
                              ParentId  = e.ParentId,
                              Position  = e.Position,
                              Text      = e.Text,
                              Checked   = e.Checked,
                              Collapsed = e.Collapsed
                          })
                         .ToList(),
                   false);
    }

    /// <summary>
    ///     Brings the note's entry rows in line with others: updates the rows that stay, adds the new ones, then removes the rest. Removed rows are orphans of a required
    ///     relationship, so EF deletes them.
    /// </summary>
    private static void SetEntries(NoteDbo note, List<NoteEntryDbo> rows, bool withCollapsed)
    {
        var stored = note.Entries.ToDictionary(e => e.Id);
        foreach (var row in rows)
        {
            if (!stored.Remove(row.Id, out var entry))
            {
                note.Entries.Add(row);
                continue;
            }

            entry.ParentId = row.ParentId;
            entry.Position = row.Position;
            entry.Text     = row.Text;
            entry.Checked  = row.Checked;
            if (withCollapsed)
                entry.Collapsed = row.Collapsed;
        }

        foreach (var entry in stored.Values)
            note.Entries.Remove(entry);
    }

    private static List<NoteEntryDbo> GetEntries(Guid noteId, NoteChangeData change)
        => change.Items is null
               ? []
               : SyncMaps.ToEntries(noteId, change.Items);
}