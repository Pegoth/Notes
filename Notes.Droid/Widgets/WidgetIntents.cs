using Android.Appwidget;
using Android.Content;

namespace Notes.Droid.Widgets;

/// <summary>
///     The widgets' clicks. Request codes are unique per widget id and use, because a PendingIntent is identified by its request code and
///     its intent without the extras.
/// </summary>
public static class WidgetIntents
{
    // MainActivity opens the note or group these name
    public const string NoteIdExtra  = "noteId";
    public const string GroupIdExtra = "groupId";

    // WidgetClickActivity opens the address this holds
    public const string LinkExtra = "link";

    /// <summary>
    ///     The list's click template; each row adds its note, group or link with a fill-in intent.
    /// </summary>
    public static PendingIntent RowTemplate(Context context, int widgetId)
        => PendingIntent.GetActivity(context,
                                     GetRequestCode(widgetId, Use.RowTemplate),
                                     new Intent(context, typeof(WidgetClickActivity)).AddFlags(ActivityFlags.NewTask)!,
                                     PendingIntentFlags.Mutable | PendingIntentFlags.UpdateCurrent)!;

    public static PendingIntent OpenApp(Context context, int widgetId)
        => Open(context, widgetId, CreateMainIntent(context));

    public static PendingIntent OpenGroup(Context context, int widgetId, Guid groupId)
        => Open(context, widgetId, CreateMainIntent(context).PutExtra(GroupIdExtra, groupId.ToString())!);

    public static PendingIntent OpenNote(Context context, int widgetId, Guid noteId)
        => Open(context, widgetId, CreateMainIntent(context).PutExtra(NoteIdExtra, noteId.ToString())!);

    /// <summary>
    ///     The header's refresh button: a broadcast to the widget's provider, which schedules a refresh.
    /// </summary>
    public static PendingIntent Refresh(Context context, WidgetKind kind, int widgetId)
        => PendingIntent.GetBroadcast(context,
                                      GetRequestCode(widgetId, Use.Refresh),
                                      new Intent(NotesWidgetProviderBase.RefreshAction).SetComponent(WidgetRenderer.GetProvider(context, kind)),
                                      PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    /// <summary>
    ///     Chooses another group or note for the widget.
    /// </summary>
    public static PendingIntent Configure(Context context, WidgetKind kind, int widgetId)
    {
        var intent = new Intent(context,
                                kind == WidgetKind.Group
                                    ? typeof(GroupWidgetConfigureActivity)
                                    : typeof(SingleNoteWidgetConfigureActivity));

        intent.PutExtra(AppWidgetManager.ExtraAppwidgetId, widgetId);
        intent.AddFlags(ActivityFlags.NewTask);
        return PendingIntent.GetActivity(context, GetRequestCode(widgetId, Use.Configure), intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }

    public static Intent FillInNote(Guid noteId)
        => new Intent().PutExtra(NoteIdExtra, noteId.ToString())!;

    // A row of the All widget opens the app as it is
    public static Intent FillInGroup(Guid? groupId)
        => groupId is {} id
               ? new Intent().PutExtra(GroupIdExtra, id.ToString())!
               : new();

    public static Intent FillInLink(string address)
        => new Intent().PutExtra(LinkExtra, address)!;

    /// <summary>
    ///     Opens the app at the note or group that a row's click named.
    /// </summary>
    public static Intent CreateMainIntent(Context context, Intent? click)
    {
        var intent = CreateMainIntent(context);
        foreach (var name in new[] { NoteIdExtra, GroupIdExtra })
            if (click?.GetStringExtra(name) is {} id)
                intent.PutExtra(name, id);

        return intent;
    }

    private static PendingIntent Open(Context context, int widgetId, Intent intent)
        => PendingIntent.GetActivity(context, GetRequestCode(widgetId, Use.Open), intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    private static Intent CreateMainIntent(Context context)
        => new Intent(context, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask)!;

    private static int GetRequestCode(int widgetId, Use use)
        => widgetId * 8 + (int) use;

    private enum Use
    {
        RowTemplate,
        Open,
        Refresh,
        Configure
    }
}