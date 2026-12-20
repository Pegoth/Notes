using Notes.API.Models.Responses.Sync.Sub;

namespace Notes.API.Models.Responses.Sync;

/// <summary>
///     One result per change, in the order of the request.
/// </summary>
public class SyncPushResponse
{
    public required GroupSyncResultData[] Groups { get; set; }

    public required NoteSyncResultData[] Notes { get; set; }

    public required DashboardSyncResultData[] Dashboards { get; set; }
}
