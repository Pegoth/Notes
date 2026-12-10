using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Responses.Auth;

public class MeResponse
{
    public required uint UserId { get; set; }

    public required string UserName { get; set; }

    public required bool IsAdmin { get; set; }

    public required uint SessionId { get; set; }

    public required SessionKind SessionKind { get; set; }

    /// <summary>
    ///     Admin actions are allowed until then without asking for the password again. Null when the session was never reauthenticated.
    /// </summary>
    public DateTime? FreshUntil { get; set; }
}