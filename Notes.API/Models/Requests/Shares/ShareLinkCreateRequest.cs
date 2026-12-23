namespace Notes.API.Models.Requests.Shares;

public class ShareLinkCreateRequest
{
    public required Guid NoteId { get; set; }

    /// <summary>
    ///     Whether the note is shown to anyone with the link, without a login and read only. Otherwise users of the server can accept it like an invitation.
    /// </summary>
    public required bool IsPublic { get; set; }

    /// <summary>
    ///     Whether someone who accepts it may change the title and the content. Ignored for a public link.
    /// </summary>
    public required bool CanEdit { get; set; }

    /// <summary>
    ///     Whether the link works only once.
    /// </summary>
    public required bool SingleUse { get; set; }

    /// <summary>
    ///     Until when the link works, or null for no end.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }
}