using Android.Content;
using Android.Util;
using Notes.Droid.Widgets;

namespace Notes.Droid.Work;

/// <summary>
///     After an app update: installing stops the app, which cancels its jobs, and the launcher still holds views built with the old resources.
/// </summary>
[BroadcastReceiver(Name = "link.pegoth.notes.work.PackageReplacedReceiver", Exported = false)]
[IntentFilter([Intent.ActionMyPackageReplaced])]
public sealed class PackageReplacedReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != Intent.ActionMyPackageReplaced)
            return;

        var pending = GoAsync()!;
        Task.Run(async () =>
        {
            try
            {
                WidgetScheduler.Update(context);
                await WidgetRenderer.UpdateAllAsync(context);
            }
            catch (Exception e)
            {
                Log.Error(MainActivity.LogTag, $"Widget restore after the update failed: {e}");
            }
            finally
            {
                pending.Finish();
            }
        });
    }
}