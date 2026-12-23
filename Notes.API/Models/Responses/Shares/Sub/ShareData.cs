namespace Notes.API.Models.Responses.Shares.Sub;

/// <summary>
///     Someone the user shares a note with, or invited to it.
/// </summary>
public class ShareData
{
    public required uint Id { get; set; }

    public required Guid NoteId { get; set; }

    /// <summary>
    ///     While the invitation is open, the name as the user typed it: whether anybody has it isn't told.
    /// </summary>
    public required string UserName { get; set; }

    public required bool CanEdit { get; set; }

    /// <summary>
    ///     False while the invitation is open.
    /// </summary>
    public required bool Accepted { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     Until when the invitation can be accepted. Null without an end, and once it was accepted.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }

    public DateTime? AcceptedAt { get; set; }
}