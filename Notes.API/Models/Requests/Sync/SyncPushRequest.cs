using Notes.API.Models.Requests.Sync.Sub;

namespace Notes.API.Models.Requests.Sync;

/// <summary>
///     At most 200 changes in all. Groups are applied before notes.
/// </summary>
public class SyncPushRequest
{
    public required GroupChangeData[] Groups { get; set; }

    public required NoteChangeData[] Notes { get; set; }
}