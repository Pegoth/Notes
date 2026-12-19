namespace Notes.API.Models.Responses.Admin.Sub;

public class AdminUserData
{
    public required uint Id { get; set; }

    public required string UserName { get; set; }

    public required bool IsAdmin { get; set; }

    public required bool TwoFactorEnabled { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     The latest activity of any of the user's sessions. Null when the user has none.
    /// </summary>
    public DateTime? LastSeenAt { get; set; }

    /// <summary>
    ///     Live notes only.
    /// </summary>
    public required int NoteCount { get; set; }
}