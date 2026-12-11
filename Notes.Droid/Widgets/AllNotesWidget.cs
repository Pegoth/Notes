using Android.Appwidget;
using Android.Content;

namespace Notes.Droid.Widgets;

/// <summary>
///     Every note, as cards in their manual order.
/// </summary>
[BroadcastReceiver(Name = "link.pegoth.notes.widget.AllNotesWidget", Exported = true, Label = "@string/widget_all_label")]
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate])]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/widget_all_info")]
public sealed class AllNotesWidget : NotesWidgetProviderBase
{
    protected override WidgetKind Kind => WidgetKind.All;
}