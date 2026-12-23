namespace Notes.API.Models.Requests.Shares;

public class ShareUpdateRequest
{
    public required bool CanEdit { get; set; }

    /// <summary>
    ///     Until when the invitation can be accepted, or null for no end. Ignored once it was accepted.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }
}