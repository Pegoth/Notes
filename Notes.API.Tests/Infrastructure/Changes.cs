using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     Sync push change bodies, shaped like <c>GroupChangeData</c> and <c>NoteChangeData</c>.
/// </summary>
public static class Changes
{
    public static object Group(Guid id, string name, long? baseRevision = null, bool deleted = false)
        => new
        {
            id,
            baseRevision,
            deleted,
            name
        };

    public static object Note
    (
        Guid     id,
        long?    baseRevision = null,
        string   title        = "Title",
        string?  text         = "Text",
        Guid?    groupId      = null,
        string   sortKey      = "a",
        bool     deleted      = false,
        NoteType type         = NoteType.Text
    )
        => new
        {
            id,
            baseRevision,
            deleted,
            groupId,
            type,
            title,
            text,
            items = (object[]?) null,
            sortKey
        };

    public static object Checklist(Guid id, object[] items, long? baseRevision = null, string title = "List", string sortKey = "a")
        => new
        {
            id,
            baseRevision,
            deleted = false,
            groupId = (Guid?) null,
            type    = NoteType.Checklist,
            title,
            text = (string?) null,
            items,
            sortKey
        };

    public static object Item(Guid id, string text, bool isChecked = false, bool collapsed = false, params object[] children)
        => new
        {
            id,
            text,
            @checked = isChecked,
            collapsed,
            children
        };
}