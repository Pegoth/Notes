using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Requests.Sync.Sub;

/// <summary>
///     The full state of a note, not a diff. Validated per change by the sync service, so one invalid change doesn't fail the push.
///     Only the id and the base revision matter for deletes.
/// </summary>
[ValidateNever]
public class NoteChangeData
{
    public required Guid Id { get; set; }

    /// <summary>
    ///     The server revision this change is based on. Null for a note the client created.
    /// </summary>
    public long? BaseRevision { get; set; }

    public required bool Deleted { get; set; }

    /// <summary>
    ///     A missing or deleted group is stored as null.
    /// </summary>
    public Guid? GroupId { get; set; }

    public required NoteType Type { get; set; }

    /// <summary>
    ///     At most 500 characters.
    /// </summary>
    public required string Title { get; set; }

    /// <summary>
    ///     Required for text notes (at most 100 000 characters), null for checklists.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    ///     Required for checklists, null for text notes. At most 2000 entries, 8 levels deep, 2000 characters each, with unique ids.
    /// </summary>
    public List<ChecklistItemData>? Items { get; set; }

    /// <summary>
    ///     1 to 256 base62 characters (<c>[0-9A-Za-z]</c>), compared ordinally.
    /// </summary>
    public required string SortKey { get; set; }

    /// <summary>
    ///     Pinned notes are listed before the others.
    /// </summary>
    public required bool Pinned { get; set; }
}