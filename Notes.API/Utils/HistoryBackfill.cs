using Microsoft.EntityFrameworkCore;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Utils;

/// <summary>
///     Gives the notes that existed before the history an <see cref="NoteVersionKind.Imported" /> version, so their first edit has something to compare with.
/// </summary>
public static class HistoryBackfill
{
    /// <summary>
    ///     Adds a version with the current content of every live note that has none, in revision order. It takes the note's revision and last change time.
    /// </summary>
    /// <returns>The number of versions added.</returns>
    public static async Task<int> RunAsync(NotesDbContext db, CancellationToken cancellationToken = default)
    {
        var notes = await db.Notes
                            .Include(n => n.Entries)
                            .Where(n => n.DeletedAt == null && !db.NoteVersions.Any(v => v.NoteId == n.Id))
                            .OrderBy(n => n.Revision)
                            .ToListAsync(cancellationToken);

        foreach (var note in notes)
        {
            var version = new NoteVersionDbo
            {
                UserId    = note.UserId,
                NoteId    = note.Id,
                Revision  = note.Revision,
                Kind      = NoteVersionKind.Imported,
                CreatedAt = note.UpdatedAt,
                UpdatedAt = note.UpdatedAt,
                SortKey   = note.SortKey
            };

            HistoryMaps.CopyContent(note, version);
            db.NoteVersions.Add(version);
        }

        await db.SaveChangesAsync(cancellationToken);
        return notes.Count;
    }
}
