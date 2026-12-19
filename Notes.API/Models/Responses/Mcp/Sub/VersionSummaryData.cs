using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Mcp.Sub;

public class VersionSummaryData
{
    public required long VersionId { get; set; }

    public required Guid NoteId { get; set; }

    public required string Title { get; set; }

    public required NoteVersionKind Kind { get; set; }

    /// <summary>
    ///     The device or AI app that made the change. Null for versions from before history was kept.
    /// </summary>
    public string? Device { get; set; }

    public required bool ByThisConnection { get; set; }

    public required DateTime StartedAt { get; set; }

    /// <summary>
    ///     The last edit of the version: edits close together are one version.
    /// </summary>
    public required DateTime EndedAt { get; set; }

    /// <summary>
    ///     Whether the note is deleted now.
    /// </summary>
    public required bool NoteDeleted { get; set; }
}
