using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.History.Sub;

/// <summary>
///     What a version did to one note.
/// </summary>
public class VersionNoteData
{
    /// <summary>
    ///     Never reused; gives the order of a note's changes.
    /// </summary>
    public required long Id { get; set; }

    public required long VersionId { get; set; }

    public required Guid NoteId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this change.
    /// </summary>
    public required long Revision { get; set; }

    public required VersionChangeKind Kind { get; set; }

    /// <summary>
    ///     The note before the version. Null when it was created or restored.
    /// </summary>
    public NoteSnapshotData? Before { get; set; }

    /// <summary>
    ///     The note after the version. Null when it was deleted. Without a body (neither text nor items) when that is the same as in <see cref="Before" />.
    /// </summary>
    public NoteSnapshotData? After { get; set; }
}