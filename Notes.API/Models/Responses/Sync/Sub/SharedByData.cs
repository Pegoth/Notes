namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     Where a received note comes from.
/// </summary>
public class SharedByData
{
    public required string UserName { get; set; }

    /// <summary>
    ///     Whether the user may change the title and the content. The rest of the note is always their own.
    /// </summary>
    public required bool CanEdit { get; set; }

    /// <summary>
    ///     Whether it is no longer shared: the note then waits for the user to adopt or delete it.
    /// </summary>
    public required bool Ended { get; set; }
}