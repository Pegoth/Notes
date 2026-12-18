using System.Text.Json;
using Notes.API.Models.Responses.History.Sub;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models;

namespace Notes.API.Utils;

/// <summary>
///     Maps note versions between the database model, the notes and the DTOs.
/// </summary>
public static class HistoryMaps
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>
    ///     Copies the content and placement of a note whose <see cref="NoteDbo.Entries" /> are loaded. Call it before a delete clears them: tombstones have no content.
    /// </summary>
    public static void CopyContent(NoteDbo note, NoteVersionDbo version)
    {
        version.Type    = note.Type;
        version.Title   = note.Title;
        version.Text    = note.Text;
        version.Items   = ToJson(SyncMaps.ToItemData(note));
        version.GroupId = note.GroupId;
        version.SortKey = note.SortKey;
        version.Pinned  = note.Pinned;
    }

    public static NoteVersionData ToData(NoteVersionDbo version)
        => new()
        {
            Id          = version.Id,
            NoteId      = version.NoteId,
            Revision    = version.Revision,
            Kind        = version.Kind,
            SessionId   = version.SessionId,
            SessionKind = version.SessionKind,
            DeviceName  = version.DeviceName,
            UserAgent   = version.UserAgent,
            CreatedAt   = version.CreatedAt,
            UpdatedAt   = version.UpdatedAt,
            Type        = version.Type,
            Title       = version.Title,
            Text        = version.Text,
            Items       = FromJson(version.Items),
            GroupId     = version.GroupId,
            SortKey     = version.SortKey,
            Pinned      = version.Pinned
        };

    /// <summary>
    ///     The characters a version adds to a response, for the page size limit.
    /// </summary>
    public static long GetSize(NoteVersionDbo version)
        => version.Title.Length + (version.Text?.Length ?? 0) + (version.Items?.Length ?? 0);

    private static string? ToJson(List<ChecklistItemData>? items)
        => items is null
               ? null
               : JsonSerializer.Serialize(items, Json);

    private static List<ChecklistItemData>? FromJson(string? items)
        => items is null
               ? null
               : JsonSerializer.Deserialize<List<ChecklistItemData>>(items, Json);
}
