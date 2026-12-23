namespace Notes.API.Models.Responses.Shares;

/// <summary>
///     What a user of the server gets by accepting a link.
/// </summary>
public class ShareLinkOfferResponse
{
    /// <summary>
    ///     Who shares the note.
    /// </summary>
    public required string UserName { get; set; }

    public required string NoteTitle { get; set; }

    public required bool CanEdit { get; set; }

    public required bool SingleUse { get; set; }

    /// <summary>
    ///     Until when it can be accepted. Null without an end.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>
    ///     Whether the user made the link themselves.
    /// </summary>
    public required bool IsOwn { get; set; }

    /// <summary>
    ///     The user's own note, when they made the link or have accepted the note already.
    /// </summary>
    public Guid? NoteId { get; set; }
}