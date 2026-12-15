using System.Text.Json.Serialization;

namespace Notes.Droid.Widgets;

/// <summary>
///     GET /api/Widget, and the data of the SPA's snapshot (the same shape).
/// </summary>
public sealed class WidgetResponse
{
    public required long Revision { get; set; }

    public required List<WidgetGroupData> Groups { get; set; }

    public required List<WidgetNoteData> Notes { get; set; }
}

public sealed class WidgetGroupData
{
    public required Guid Id { get; set; }

    public required string Name { get; set; }

    // Not on the All widget; missing in caches written before 1.1
    public bool HiddenFromHome { get; set; }
}

public sealed class WidgetNoteData
{
    public required Guid Id { get; set; }

    public Guid? GroupId { get; set; }

    public required NoteType Type { get; set; }

    public required string Title { get; set; }

    // Listed first, with a pin; missing in caches written before 1.1
    public bool Pinned { get; set; }

    // Text notes
    public string? Text { get; set; }

    // Checklists
    public List<ChecklistItemData>? Items { get; set; }
}

public sealed class ChecklistItemData
{
    public required Guid Id { get; set; }

    public required string Text { get; set; }

    public required bool Checked { get; set; }

    public required bool Collapsed { get; set; }

    public required List<ChecklistItemData> Children { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<NoteType>))]
public enum NoteType
{
    Text,
    Checklist
}

/// <summary>
///     Where the cached data came from.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<WidgetSource>))]
public enum WidgetSource
{
    // The SPA's snapshot of its local data
    App,

    // GET /api/Widget
    Server
}

/// <summary>
///     The contents of widget-cache.json.
/// </summary>
public sealed class WidgetCacheData
{
    public required WidgetSource Source { get; set; }

    // The app had local changes the server didn't have yet, so its data is newer than the server's
    public required bool Pending { get; set; }

    // The sync revision the data belongs to; the job sends it as If-None-Match
    public required long Revision { get; set; }

    public required WidgetResponse Data { get; set; }
}