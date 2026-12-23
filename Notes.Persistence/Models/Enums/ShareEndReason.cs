namespace Notes.Persistence.Models.Enums;

public enum ShareEndReason
{
    /// <summary>
    ///     The owner stopped sharing the note.
    /// </summary>
    Stopped,

    /// <summary>
    ///     The owner deleted the note.
    /// </summary>
    Deleted,

    /// <summary>
    ///     The owner's account was deleted.
    /// </summary>
    AccountDeleted
}