using Android.Appwidget;
using Android.Content;
using Android.OS;
using Android.Util;
using Notes.Droid.Work;

namespace Notes.Droid.Widgets;

/// <summary>
///     The widgets' shared provider: renders from the cache and keeps the refresh job scheduled. Never touches the network.
/// </summary>
public abstract class NotesWidgetProviderBase : AppWidgetProvider
{
    /// <summary>
    ///     The header's refresh button.
    /// </summary>
    public const string RefreshAction = "link.pegoth.notes.action.REFRESH_WIDGETS";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null && intent?.Action == RefreshAction)
        {
            WidgetScheduler.RefreshNow(context);
            return;
        }

        base.OnReceive(context, intent);
    }

    public override void OnUpdate(Context? context, AppWidgetManager? appWidgetManager, int[]? appWidgetIds)
    {
        if (context is null)
            return;

        RunAsync(context,
                 async () =>
                 {
                     await WidgetRenderer.UpdateAllAsync(context);
                     WidgetScheduler.Update(context);

                     // Signed in, but nothing was fetched yet
                     if (new AppSettings(context).HasDeviceToken && await WidgetCache.ReadAsync(context) is null)
                         WidgetScheduler.RefreshNow(context);
                 });
    }

    // Tables are lined up for the widget's width
    public override void OnAppWidgetOptionsChanged(Context? context, AppWidgetManager? appWidgetManager, int appWidgetId, Bundle? newOptions)
    {
        if (context is not null)
            RunAsync(context, () => WidgetRenderer.UpdateAllAsync(context));
    }

    public override void OnDeleted(Context? context, int[]? appWidgetIds)
    {
        if (context is null || appWidgetIds is null)
            return;

        new AppSettings(context).RemoveWidgetTargets(appWidgetIds);
        WidgetScheduler.Update(context, appWidgetIds);
    }

    // The last widget of this kind was removed; the job stays while widgets of the other kinds exist
    public override void OnDisabled(Context? context)
    {
        if (context is not null)
            WidgetScheduler.Update(context);
    }

    // The receiver's work continues off the main thread, because the cache can be large
    private void RunAsync(Context context, Func<Task> work)
    {
        var pending = GoAsync()!;
        Task.Run(async () =>
        {
            try
            {
                await work();
            }
            catch (Exception e)
            {
                Log.Error(MainActivity.LogTag, $"Widget update failed: {e}");
            }
            finally
            {
                pending.Finish();
            }
        });
    }
}