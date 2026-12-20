using Notes.API.Models.Responses.Mcp.Enums;

namespace Notes.API.Models.Responses.Mcp.Sub;

public class GroupVersionData
{
    public required long VersionId { get; set; }

    public required Guid GroupId { get; set; }

    public required VersionKind Kind { get; set; }

    /// <summary>
    ///     The name after the change, or before it for a delete.
    /// </summary>
    public required string Name { get; set; }

    /// <summary>
    ///     The name before an edit that changed it.
    /// </summary>
    public string? PreviousName { get; set; }

    /// <summary>
    ///     Whether the home page leaves out its notes, after the change or before a delete.
    /// </summary>
    public required bool HiddenFromHome { get; set; }

    /// <summary>
    ///     The device or AI app that made the change.
    /// </summary>
    public string? Device { get; set; }

    public required bool ByThisConnection { get; set; }

    public required DateTime StartedAt { get; set; }

    /// <summary>
    ///     The last change of the version: changes close together are one version.
    /// </summary>
    public required DateTime EndedAt { get; set; }

    /// <summary>
    ///     Whether the group is deleted now.
    /// </summary>
    public required bool GroupDeleted { get; set; }
}