using System.ComponentModel.DataAnnotations;
using Notes.API.Utils;

namespace Notes.API.Models.Requests.Shares;

public class ShareCreateRequest
{
    public required Guid NoteId { get; set; }

    [Required]
    [UserName]
    public required string UserName { get; set; }

    /// <summary>
    ///     Whether they may change the title and the content.
    /// </summary>
    public required bool CanEdit { get; set; }

    /// <summary>
    ///     Until when the invitation can be accepted, or null for no end.
    /// </summary>
    public DateTime? ExpiresAt { get; set; }
}