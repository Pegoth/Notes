namespace Notes.API.Models.Responses.Shares.Sub;

public class IgnoredUserData
{
    public required uint Id { get; set; }

    public required string UserName { get; set; }

    public required DateTime CreatedAt { get; set; }
}