namespace Notes.Persistence.Models.Enums;

/// <summary>
///     What a version did to a note or group. Stored as numbers: append only.
/// </summary>
public enum VersionChangeKind
{
    /// <summary>
    ///     It didn't exist before.
    /// </summary>
    Created,
    Edited,

    /// <summary>
    ///     It was deleted. Only the state before that is kept.
    /// </summary>
    Deleted,

    /// <summary>
    ///     A deleted note or group came back.
    /// </summary>
    Restored,

    /// <summary>
    ///     An edit that was taken back within the version. It doesn't count and isn't shown.
    /// </summary>
    Unchanged
}