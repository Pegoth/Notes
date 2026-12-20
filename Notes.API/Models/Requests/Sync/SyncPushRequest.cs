using Notes.API.Models.Requests.Sync.Sub;

namespace Notes.API.Models.Requests.Sync;

/// <summary>
///     At most 200 changes in all. Groups are applied first, then notes, then dashboards.
/// </summary>
public class SyncPushRequest
{
    public required GroupChangeData[] Groups { get; set; }

    public required NoteChangeData[] Notes { get; set; }

    public required DashboardChangeData[] Dashboards { get; set; }
}
