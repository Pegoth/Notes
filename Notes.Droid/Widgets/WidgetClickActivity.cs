using Android.Content.PM;

namespace Notes.Droid.Widgets;

/// <summary>
///     What a tap in a widget's list starts, because a list has one target for all its rows: it opens the link outside the app, or the note or group in it, and is gone before
///     anything shows. So a link doesn't bring Notes to the front.
/// </summary>
[Activity(Name = "link.pegoth.notes.WidgetClickActivity",
          Theme = "@android:style/Theme.NoDisplay",
          Exported = false,
          ExcludeFromRecents = true,
          NoHistory = true,
          TaskAffinity = "",
          LaunchMode = LaunchMode.Multiple)]
public sealed class WidgetClickActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (Intent?.GetStringExtra(WidgetIntents.LinkExtra) is {} address)
            LinkOpener.Open(this, address);
        else
            StartActivity(WidgetIntents.CreateMainIntent(this, Intent));

        Finish();
    }
}