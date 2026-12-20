using Notes.API.Models.Responses.History.Sub;

namespace Notes.API.Models.Responses.History;

public class HistoryPullResponse
{
    /// <summary>
    ///     Send it as <c>since</c> next time. Null for a page of older versions (<c>before</c>), which doesn't change the cursor.
    /// </summary>
    public long? Cursor { get; set; }

    /// <summary>
    ///     True when this is the newest page of the whole history instead of what came after <c>since</c>. The client then drops its copy first.
    /// </summary>
    public required bool Full { get; set; }

    /// <summary>
    ///     True when more versions are waiting: older ones after a full page or a page of older versions (send the lowest id as <c>before</c>), otherwise newer ones
    ///     (send <see cref="Cursor" />).
    /// </summary>
    public required bool More { get; set; }

    /// <summary>
    ///     Versions with a lower id are gone.
    /// </summary>
    public required long Floor { get; set; }

    /// <summary>
    ///     Newest first when older ones may follow, otherwise oldest first.
    /// </summary>
    public required VersionData[] Versions { get; set; }

    /// <summary>
    ///     What the <see cref="Versions" /> did to notes. After a cursor, only the changes written since then.
    /// </summary>
    public required VersionNoteData[] Notes { get; set; }

    /// <summary>
    ///     What the <see cref="Versions" /> did to groups. After a cursor, only the changes written since then.
    /// </summary>
    public required VersionGroupData[] Groups { get; set; }
}