namespace Notes.API.Models.Responses.Shares;

public class ShareAcceptResponse
{
    /// <summary>
    ///     The user's new note, which their next sync brings.
    /// </summary>
    public required Guid NoteId { get; set; }
}