using Notes.API.Models.Responses.Sync.Enums;

namespace Notes.API.Models.Responses.Sync.Sub;

public class DashboardSyncResultData
{
    public required Guid Id { get; set; }

    public required SyncResultStatus Status { get; set; }

    /// <summary>
    ///     The dashboard as stored on the server. Null for rejected changes and for deletes of dashboards the server doesn't have.
    /// </summary>
    public DashboardData? Dashboard { get; set; }

    /// <summary>
    ///     Why the change was rejected: <c>IdConflict</c> or <c>Invalid</c>.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    ///     What was invalid, for diagnostics.
    /// </summary>
    public string? Message { get; set; }
}
