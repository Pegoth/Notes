using Android.Content;
using Android.Content.PM;
using Android.Util;
using Java.Lang;
using _Microsoft.Android.Resource.Designer;
using String = Java.Lang.String;

namespace Notes.Droid.Update;

/// <summary>
///     Gets the result of an update's PackageInstaller session (plan §4.7). On success the system stops the app, and PackageReplacedReceiver
///     restores the widgets.
/// </summary>
[BroadcastReceiver(Name = "link.pegoth.notes.update.InstallResultReceiver", Exported = false)]
public sealed class InstallResultReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
            return;

        var status  = (PackageInstallStatus) intent.GetIntExtra(PackageInstaller.ExtraStatus, (int) PackageInstallStatus.Failure);
        var message = intent.GetStringExtra(PackageInstaller.ExtraStatusMessage);
        switch (status)
        {
            // Android asks the user first
            case PackageInstallStatus.PendingUserAction:
                if (intent.GetParcelableExtra(Intent.ExtraIntent, Class.FromType(typeof(Intent))) is Intent confirm)
                {
                    confirm.AddFlags(ActivityFlags.NewTask);
                    context.StartActivity(confirm);
                }

                break;

            case PackageInstallStatus.Success:
                Log.Info(MainActivity.LogTag, "Update installed");
                break;

            case PackageInstallStatus.FailureAborted:
                Log.Info(MainActivity.LogTag, $"Update cancelled: {message}");
                Toast.MakeText(context, ResourceConstant.String.update_cancelled, ToastLength.Long)!.Show();
                break;

            default:
                Log.Warn(MainActivity.LogTag, $"Update failed: {status} {message}");
                Toast.MakeText(context, context.GetString(ResourceConstant.String.update_failed, new String(message ?? status.ToString())), ToastLength.Long)!.Show();
                break;
        }
    }
}