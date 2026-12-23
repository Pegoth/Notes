namespace Notes.API.Models.Requests.Public;

public class PublicNoteRequest
{
    /// <summary>
    ///     The secret part of the link.
    /// </summary>
    public required string Token { get; set; }

    /// <summary>
    ///     Whether the visitor wants to use up a link that works only once. Without it, such a link only says so.
    /// </summary>
    public required bool UseUp { get; set; }
}