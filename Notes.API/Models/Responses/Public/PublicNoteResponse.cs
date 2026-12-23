using Notes.API.Models.Responses.Public.Sub;

namespace Notes.API.Models.Responses.Public;

/// <summary>
///     What a public link shows.
/// </summary>
public class PublicNoteResponse
{
    /// <summary>
    ///     Whether the link works only once.
    /// </summary>
    public required bool SingleUse { get; set; }

    /// <summary>
    ///     Null while a link that works only once waits to be used up.
    /// </summary>
    public PublicNoteData? Note { get; set; }
}