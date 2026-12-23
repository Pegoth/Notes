using Notes.API.Models.Responses.Sync.Sub;

namespace Notes.API.Models.Responses.Sync;

public class SyncPullResponse
{
    /// <summary>
    ///     The user's sync revision at the time of the pull. Send it as <c>since</c> next time.
    /// </summary>
    public required long Cursor { get; set; }

    /// <summary>
    ///     True when the response holds every live entity instead of the changes since <c>since</c>. The client then drops what isn't in it.
    /// </summary>
    public required bool Full { get; set; }

    public required GroupData[] Groups { get; set; }

    public required NoteData[] Notes { get; set; }

    public required DashboardData[] Dashboards { get; set; }

    /// <summary>
    ///     Every notice that this device should show, oldest first, whatever the cursor is.
    /// </summary>
    public required NoticeData[] Notices { get; set; }

    /// <summary>
    ///     How long after its last edit the page should send its changes (<c>Sync:SendAfterMilliseconds</c>).
    /// </summary>
    public required int SendAfterMilliseconds { get; set; }
}