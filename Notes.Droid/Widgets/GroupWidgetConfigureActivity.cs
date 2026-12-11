using Android.Appwidget;
using Android.Content.PM;
using _Microsoft.Android.Resource.Designer;
using String = Java.Lang.String;

namespace Notes.Droid.Widgets;

/// <summary>
///     Chooses the group of a <see cref="GroupWidget" />.
/// </summary>
[Activity(Name = "link.pegoth.notes.widget.GroupWidgetConfigureActivity",
          Label = "@string/configure_group_title",
          Exported = true,
          TaskAffinity = "",
          ExcludeFromRecents = true,
          ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout)]
[IntentFilter([AppWidgetManager.ActionAppwidgetConfigure])]
public sealed class GroupWidgetConfigureActivity : WidgetConfigureActivityBase
{
    protected override WidgetKind Kind => WidgetKind.Group;

    protected override int TitleId => ResourceConstant.String.configure_group_title;

    protected override int EmptyTextId => ResourceConstant.String.configure_no_groups;

    protected override IEnumerable<Choice> GetChoices(WidgetResponse data)
        => data.Groups.Select(group => new Choice(group.Id,
                                                  group.Name,
                                                  GetString(ResourceConstant.String.configure_note_count, new String(data.Notes.Count(n => n.GroupId == group.Id).ToString()))));
}