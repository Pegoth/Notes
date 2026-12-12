using Android.Content;
using Android.Text.Format;
using Android.Util;
using Android.Views;
using _Microsoft.Android.Resource.Designer;
using AndroidSettings = Android.Provider.Settings;
using AndroidUri = Android.Net.Uri;
using String = Java.Lang.String;

namespace Notes.Droid.Update;

/// <summary>
///     MainActivity's side of the self-update (plan §4.7): the check when the app comes to the foreground, the prompt, the "Install unknown
///     apps" round trip and the download dialog.
/// </summary>
public sealed class UpdateFlow(Activity activity, AppSettings settings)
{
    // The one update dialog on screen (prompt, permission or download)
    private AlertDialog? dialog;

    // The update that waits for the user to allow installing apps in the system settings
    private AvailableUpdate? waitingForPermission;

    private bool isChecking;
    private bool isInstalling;

    private bool IsBusy => dialog is not null || isInstalling || activity.IsFinishing || activity.IsDestroyed;

    /// <summary>
    ///     MainActivity resumed: continues an update that waited for the permission, offers what Settings found, or checks when it is due.
    /// </summary>
    public void Resume()
    {
        if (!AppSettings.UpdaterEnabled)
            return;

        if (waitingForPermission is {} update)
        {
            waitingForPermission = null;
            if (UpdateInstaller.CanInstall(activity))
                _ = InstallAsync(update);
            else
                ShowToast(activity.GetString(ResourceConstant.String.update_permission_denied));

            return;
        }

        if (UpdateChecker.TakeOffered() is {} offered)
            Prompt(offered);
        else
            _ = CheckAsync();
    }

    // Errors are only logged: a check the user didn't ask for never shows one
    private async Task CheckAsync()
    {
        if (isChecking || IsBusy || !settings.CheckUpdates || settings.LastUpdateCheck is {} last && DateTimeOffset.UtcNow - last < UpdateChecker.Interval)
            return;

        isChecking = true;
        try
        {
            var result = await UpdateChecker.CheckAsync(MainActivity.GetAppVersion(activity));
            if (result.Status == UpdateCheckStatus.Failed)
            {
                Log.Warn(MainActivity.LogTag, $"Update check failed: {result.Error}");
                return;
            }

            settings.LastUpdateCheck = DateTimeOffset.UtcNow;
            if (result.Status == UpdateCheckStatus.TokenRejected)
                Log.Warn(MainActivity.LogTag, "Update check: GitHub refused the token");
            else if (result.Update is {} update)
                Prompt(update);
        }
        finally
        {
            isChecking = false;
        }
    }

    private void Prompt(AvailableUpdate update)
    {
        if (IsBusy)
            return;

        var text = activity.GetString(ResourceConstant.String.update_text,
                                      new String(update.Version),
                                      new String(Formatter.FormatShortFileSize(activity, update.Size) ?? ""),
                                      new String(MainActivity.GetAppVersion(activity)));

        Show(new AlertDialog.Builder(activity).SetTitle(ResourceConstant.String.update_title)!
                                              .SetMessage(text)!
                                              .SetPositiveButton(ResourceConstant.String.update_install, (_, _) => Start(update))!
                                              .SetNegativeButton(ResourceConstant.String.update_later, (_, _) => {})!);
    }

    // The permission comes first, so the APK isn't downloaded for nothing
    private void Start(AvailableUpdate update)
    {
        if (UpdateInstaller.CanInstall(activity))
        {
            _ = InstallAsync(update);
            return;
        }

        Show(new AlertDialog.Builder(activity).SetTitle(ResourceConstant.String.update_permission_title)!
                                              .SetMessage(ResourceConstant.String.update_permission_text)!
                                              .SetPositiveButton(ResourceConstant.String.update_open_settings,
                                                                 (_, _) =>
                                                                 {
                                                                     waitingForPermission = update;
                                                                     activity.StartActivity(new Intent(AndroidSettings.ActionManageUnknownAppSources,
                                                                                                       AndroidUri.Parse($"package:{activity.PackageName}")));
                                                                 })!
                                              .SetNegativeButton(ResourceConstant.String.cancel, (_, _) => {})!);
    }

    private async Task InstallAsync(AvailableUpdate update)
    {
        if (isInstalling)
            return;

        isInstalling = true;
        using var cancellation = new CancellationTokenSource();

        var bar = new ProgressBar(activity, null, Android.Resource.Attribute.ProgressBarStyleHorizontal)
        {
            Max           = 1000,
            Indeterminate = update.Size <= 0
        };

        var padding = (int) (24 * activity.Resources!.DisplayMetrics!.Density);
        var frame   = new FrameLayout(activity);
        frame.SetPadding(padding, padding / 2, padding, 0);
        frame.AddView(bar, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var progressDialog = Show(new AlertDialog.Builder(activity).SetTitle(activity.GetString(ResourceConstant.String.update_downloading, new String(update.Version)))!
                                                                   .SetView(frame)!
                                                                   .SetCancelable(false)!
                                                                   .SetNegativeButton(ResourceConstant.String.cancel, (_, _) => cancellation.Cancel())!);

        // Created on the UI thread, so the reports arrive there; the bar changes only per mille
        var shown = 0;
        var progress = new Progress<long>(done =>
        {
            if (update.Size <= 0)
                return;

            var permille = (int) Math.Min(1000, done * 1000 / update.Size);
            if (permille == shown)
                return;

            shown        = permille;
            bar.Progress = permille;
        });

        try
        {
            var context = activity.ApplicationContext!;
            await Task.Run(() => UpdateInstaller.InstallAsync(context, update, progress, cancellation.Token));
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            ShowToast(activity.GetString(ResourceConstant.String.update_cancelled));
        }
        catch (Exception e)
        {
            Log.Warn(MainActivity.LogTag, $"Update download failed: {e}");

            // The trimmed Release build shows .NET's own timeout messages as resource keys
            ShowToast(activity.GetString(ResourceConstant.String.update_failed,
                                         new String(e is TimeoutException or TaskCanceledException
                                                        ? "timeout"
                                                        : e.Message)));
        }
        finally
        {
            isInstalling = false;
            progressDialog.Dismiss();
        }
    }

    private AlertDialog Show(AlertDialog.Builder builder)
    {
        var shown = builder.Create()!;
        shown.DismissEvent += (_, _) =>
        {
            if (dialog == shown)
                dialog = null;
        };

        dialog = shown;
        shown.Show();
        return shown;
    }

    private void ShowToast(string text)
        => Toast.MakeText(activity.ApplicationContext, text, ToastLength.Long)!.Show();
}