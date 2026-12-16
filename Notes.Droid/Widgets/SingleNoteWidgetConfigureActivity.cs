using Android.Appwidget;
using Android.Content.PM;
using _Microsoft.Android.Resource.Designer;

namespace Notes.Droid.Widgets;

/// <summary>
///     Chooses the note of a <see cref="SingleNoteWidget" />.
/// </summary>
[Activity(Name = "link.pegoth.notes.widget.SingleNoteWidgetConfigureActivity",
          Label = "@string/configure_note_title",
          Exported = true,
          TaskAffinity = "",
          ExcludeFromRecents = true,
          ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout)]
[IntentFilter([AppWidgetManager.ActionAppwidgetConfigure])]
public sealed class SingleNoteWidgetConfigureActivity : WidgetConfigureActivityBase
{
    protected override WidgetKind Kind => WidgetKind.Note;

    protected override int TitleId => ResourceConstant.String.configure_note_title;

    protected override int EmptyTextId => ResourceConstant.String.configure_no_notes;

    protected override IEnumerable<Choice> GetChoices(WidgetResponse data)
    {
        var groups   = data.Groups.ToDictionary(g => g.Id, g => g.Name);
        var calcText = WidgetRenderer.CalcText.Of(this);
        return data.Notes.Select(note => new Choice(note.Id,
                                                    WidgetRenderer.GetHeadline(note, calcText) ?? GetString(ResourceConstant.String.widget_note_untitled)!,
                                                    note.GroupId is {} groupId && groups.TryGetValue(groupId, out var group)
                                                        ? group
                                                        : null));
    }
}