using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     Sync push change bodies, shaped like <c>GroupChangeData</c> and <c>NoteChangeData</c>.
/// </summary>
public static class Changes
{
    public static object Group
    (
        Guid   id,
        string name,
        long?  baseRevision   = null,
        bool   deleted        = false,
        string sortKey        = "a",
        bool   hiddenFromHome = false
    )
        => new
        {
            id,
            baseRevision,
            deleted,
            name,
            sortKey,
            hiddenFromHome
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
        NoteType type         = NoteType.Text,
        bool     pinned       = false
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
            sortKey,
            pinned
        };

    public static object Checklist
    (
        Guid     id,
        object[] items,
        long?    baseRevision = null,
        string   title        = "List",
        string   sortKey      = "a",
        bool     pinned       = false,
        Guid?    groupId      = null
    )
        => new
        {
            id,
            baseRevision,
            deleted = false,
            groupId,
            type = NoteType.Checklist,
            title,
            text = (string?) null,
            items,
            sortKey,
            pinned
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

    public static object Dashboard
    (
        Guid      id,
        string    name         = "Desk",
        long?     baseRevision = null,
        bool      deleted      = false,
        string    sortKey      = "a",
        int       columns      = 4,
        int       rows         = 3,
        object[]? items        = null
    )
        => new
        {
            id,
            baseRevision,
            deleted,
            name,
            sortKey,
            columns,
            rows,
            items = items ?? []
        };

    public static object Tile
    (
        Guid  noteId,
        int   x      = 0,
        int   y      = 0,
        int   width  = 1,
        int   height = 1,
        Guid? page   = null,
        bool  drawer = false
    )
        => new
        {
            page,
            noteId,
            inDrawer = drawer,
            x,
            y,
            width,
            height
        };
}