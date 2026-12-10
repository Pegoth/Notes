using Notes.API.Models.Responses.Sync.Enums;

namespace Notes.API.Models.Responses.Sync.Sub;

public class GroupSyncResultData
{
    public required Guid Id { get; set; }

    public required SyncResultStatus Status { get; set; }

    /// <summary>
    ///     The group as stored on the server. Null for rejected changes and for deletes of groups the server doesn't have.
    /// </summary>
    public GroupData? Group { get; set; }

    /// <summary>
    ///     Why the change was rejected: <c>IdConflict</c> or <c>Invalid</c>.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    ///     What was invalid, for diagnostics.
    /// </summary>
    public string? Message { get; set; }
}