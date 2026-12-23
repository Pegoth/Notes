using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.History.Sub;

/// <summary>
///     What one session changed in one go. The changes come apart from it.
/// </summary>
public class VersionData
{
    /// <summary>
    ///     Never reused; gives the order of the versions.
    /// </summary>
    public required long Id { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this version.
    /// </summary>
    public required long Revision { get; set; }

    public SessionKind? SessionKind { get; set; }

    public string? DeviceName { get; set; }

    public string? UserAgent { get; set; }

    /// <summary>
    ///     The other user who changed the shared notes of this version, instead of a session of the user. Null for the user's own changes.
    /// </summary>
    public string? AuthorName { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     The last change added to this version.
    /// </summary>
    public required DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     How many notes it changed. A version with neither notes nor groups left was taken back, and isn't shown.
    /// </summary>
    public required int NoteCount { get; set; }

    public required int GroupCount { get; set; }
}