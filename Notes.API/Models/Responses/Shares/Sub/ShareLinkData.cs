namespace Notes.API.Models.Responses.Shares.Sub;

/// <summary>
///     A link to one of the user's notes.
/// </summary>
public class ShareLinkData
{
    public required uint Id { get; set; }

    public required Guid NoteId { get; set; }

    /// <summary>
    ///     The secret part of the link, so it can be copied again.
    /// </summary>
    public required string Token { get; set; }

    /// <summary>
    ///     Whether it shows the note to anyone, without a login.
    /// </summary>
    public required bool IsPublic { get; set; }

    /// <summary>
    ///     What someone who accepts it may do. False for a public link.
    /// </summary>
    public required bool CanEdit { get; set; }

    public required bool SingleUse { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     Until when it works. Null without an end.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    /// <summary>
    ///     How often a public link was opened.
    /// </summary>
    public required int OpenCount { get; set; }

    public DateTime? LastOpenedAt { get; set; }
}