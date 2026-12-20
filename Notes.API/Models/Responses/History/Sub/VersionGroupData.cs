using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.History.Sub;

/// <summary>
///     What a version did to one group.
/// </summary>
public class VersionGroupData
{
    /// <summary>
    ///     Never reused; gives the order of a group's changes.
    /// </summary>
    public required long Id { get; set; }

    public required long VersionId { get; set; }

    public required Guid GroupId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this change.
    /// </summary>
    public required long Revision { get; set; }

    public required VersionChangeKind Kind { get; set; }

    /// <summary>
    ///     The group before the version. Null when it was created or restored.
    /// </summary>
    public GroupSnapshotData? Before { get; set; }

    /// <summary>
    ///     The group after the version. Null when it was deleted.
    /// </summary>
    public GroupSnapshotData? After { get; set; }
}