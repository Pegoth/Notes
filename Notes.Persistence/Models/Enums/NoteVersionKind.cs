namespace Notes.Persistence.Models.Enums;

public enum NoteVersionKind
{
    /// <summary>
    ///     The note was created.
    /// </summary>
    Created,

    /// <summary>
    ///     The content changed.
    /// </summary>
    Edited,

    /// <summary>
    ///     The note was deleted. The version holds the content it had before.
    /// </summary>
    Deleted,

    /// <summary>
    ///     An edit brought a deleted note back.
    /// </summary>
    Restored,

    /// <summary>
    ///     The baseline of a note that existed before the history did.
    /// </summary>
    Imported
}
