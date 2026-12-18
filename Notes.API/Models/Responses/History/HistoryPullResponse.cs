using Notes.API.Models.Responses.History.Sub;

namespace Notes.API.Models.Responses.History;

public class HistoryPullResponse
{
    /// <summary>
    ///     Send it as <c>since</c> next time.
    /// </summary>
    public required long Cursor { get; set; }

    /// <summary>
    ///     True when the versions start from the beginning instead of <c>since</c>. The client then drops its copy first.
    /// </summary>
    public required bool Full { get; set; }

    /// <summary>
    ///     True when more versions are waiting: pull again with <see cref="Cursor" />.
    /// </summary>
    public required bool More { get; set; }

    /// <summary>
    ///     Versions with a lower id are gone, except each note's latest.
    /// </summary>
    public required long Floor { get; set; }

    /// <summary>
    ///     The highest revision of a purged tombstone: a note whose latest version is a delete at or below it is gone with its history.
    /// </summary>
    public required long PurgedRevision { get; set; }

    /// <summary>
    ///     The server's <c>History:MergeWithinMinutes</c>.
    /// </summary>
    public required int MergeWithinMinutes { get; set; }

    /// <summary>
    ///     Ordered by revision, then id.
    /// </summary>
    public required NoteVersionData[] Versions { get; set; }
}
