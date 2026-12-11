using Android.Appwidget;
using Android.Content;

namespace Notes.Droid.Widgets;

/// <summary>
///     One note, a row per text line or checklist entry. The note is chosen in <see cref="SingleNoteWidgetConfigureActivity" />.
/// </summary>
[BroadcastReceiver(Name = "link.pegoth.notes.widget.SingleNoteWidget", Exported = true, Label = "@string/widget_note_label")]
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate])]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/widget_note_info")]
public sealed class SingleNoteWidget : NotesWidgetProviderBase
{
    protected override WidgetKind Kind => WidgetKind.Note;
}