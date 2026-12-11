using Android.App.Job;
using Android.Appwidget;
using Android.Content;
using Java.Lang;
using Notes.Droid.Widgets;
using Enum = System.Enum;

namespace Notes.Droid.Work;

/// <summary>
///     Schedules <see cref="WidgetRefreshJob" /> (plan §4.5): periodically while at least one widget exists, and once for the refresh button.
/// </summary>
public static class WidgetScheduler
{
    public const int PeriodicJobId = 1;
    public const int OneShotJobId  = 2;

    /// <summary>
    ///     Schedules the periodic job when widgets exist and the refresh isn't off, and cancels it otherwise. An identical pending job is kept, because
    ///     scheduling again would restart its period.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="removedWidgetIds">Widgets being removed, which may still be counted.</param>
    public static void Update(Context context, int[]? removedWidgetIds = null)
    {
        var scheduler = GetScheduler(context);
        var minutes   = new AppSettings(context).WidgetRefreshMinutes;
        if (minutes <= 0 || CountWidgets(context, removedWidgetIds ?? []) == 0)
        {
            scheduler.Cancel(PeriodicJobId);
            return;
        }

        var interval = (long) TimeSpan.FromMinutes(minutes).TotalMilliseconds;
        var flex     = interval / 3;
        if (scheduler.GetPendingJob(PeriodicJobId) is { IsPeriodic: true, IsPersisted: true, RequiredNetwork: not null } pending && pending.IntervalMillis == interval && pending.FlexMillis == flex)
            return;

        var job = new JobInfo.Builder(PeriodicJobId, GetComponent(context)).SetPeriodic(interval, flex)!
                                                                           .SetRequiredNetworkType(NetworkType.Any)!
                                                                           .SetPersisted(true)!
                                                                           .Build()!;

        scheduler.Schedule(job);
    }

    /// <summary>
    ///     Refreshes once, as soon as there is a network.
    /// </summary>
    public static void RefreshNow(Context context)
    {
        var job = new JobInfo.Builder(OneShotJobId, GetComponent(context)).SetRequiredNetworkType(NetworkType.Any)!.Build()!;
        GetScheduler(context).Schedule(job);
    }

    private static int CountWidgets(Context context, int[] removedWidgetIds)
    {
        var manager = AppWidgetManager.GetInstance(context)!;
        return Enum.GetValues<WidgetKind>()
                   .SelectMany(kind => manager.GetAppWidgetIds(WidgetRenderer.GetProvider(context, kind)) ?? [])
                   .Count(id => !removedWidgetIds.Contains(id));
    }

    private static JobScheduler GetScheduler(Context context)
        => (JobScheduler) context.GetSystemService(Context.JobSchedulerService)!;

    private static ComponentName GetComponent(Context context)
        => new(context, Class.FromType(typeof(WidgetRefreshJob)));
}