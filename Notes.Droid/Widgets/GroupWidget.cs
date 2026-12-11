using Android.Appwidget;
using Android.Content;

namespace Notes.Droid.Widgets;

/// <summary>
///     The notes of one group, as cards. The group is chosen in <see cref="GroupWidgetConfigureActivity" />.
/// </summary>
[BroadcastReceiver(Name = "link.pegoth.notes.widget.GroupWidget", Exported = true, Label = "@string/widget_group_label")]
[IntentFilter([AppWidgetManager.ActionAppwidgetUpdate])]
[MetaData(AppWidgetManager.MetaDataAppwidgetProvider, Resource = "@xml/widget_group_info")]
public sealed class GroupWidget : NotesWidgetProviderBase
{
    protected override WidgetKind Kind => WidgetKind.Group;
}