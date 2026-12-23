namespace Notes.Persistence.Models.Enums;

public enum ShareState
{
    /// <summary>
    ///     An invitation that nobody has answered.
    /// </summary>
    Waiting,

    /// <summary>
    ///     The recipient has the note, and both notes follow each other.
    /// </summary>
    Accepted,

    /// <summary>
    ///     The owner's note no longer belongs to it. The recipient still has to decide what happens to theirs.
    /// </summary>
    Ended
}