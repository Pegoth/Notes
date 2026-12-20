using Notes.API.Models.Responses.Mcp.Enums;

namespace Notes.API.Models.Responses.Mcp.Sub;

public class VersionSummaryData
{
    public required long VersionId { get; set; }

    public required Guid NoteId { get; set; }

    public required string Title { get; set; }

    public required VersionKind Kind { get; set; }

    /// <summary>
    ///     What an edit changed.
    /// </summary>
    public NotePart[]? Changed { get; set; }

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
    ///     Whether the note is deleted now.
    /// </summary>
    public required bool NoteDeleted { get; set; }
}