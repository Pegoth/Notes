namespace Notes.API.Models.Responses.Sync.Sub;

/// <summary>
///     What an open page is told (<c>GET /api/Sync/Events</c>). It pulls when its cursor is another one.
/// </summary>
public class SyncEventData
{
    /// <summary>
    ///     The user's sync revision, the <c>cursor</c> of a pull made now.
    /// </summary>
    public required long Revision { get; set; }
}
