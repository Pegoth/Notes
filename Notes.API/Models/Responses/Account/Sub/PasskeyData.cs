namespace Notes.API.Models.Responses.Account.Sub;

public class PasskeyData
{
    public required uint Id { get; set; }

    public required string Name { get; set; }

    public required DateTime CreatedAt { get; set; }

    /// <summary>
    ///     Null when it was never used.
    /// </summary>
    public DateTime? LastUsedAt { get; set; }
}