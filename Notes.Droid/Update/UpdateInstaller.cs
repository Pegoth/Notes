using System.Net;
using Android.Content;
using Android.Content.PM;
using Android.Util;

namespace Notes.Droid.Update;

/// <summary>
///     Downloads a release's APK straight into a PackageInstaller session and commits it (plan §4.7).
/// </summary>
public static class UpdateInstaller
{
    // The download may stall this long between two reads before it fails
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    // Redirects are followed by hand: the storage host GitHub redirects to refuses a request that also carries the token
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>
    ///     Whether the user allowed Notes to install apps ("Install unknown apps").
    /// </summary>
    public static bool CanInstall(Context context)
        => context.PackageManager!.CanRequestPackageInstalls();

    /// <summary>
    ///     Downloads the APK into a new session and commits it. The result reaches <see cref="InstallResultReceiver" />; a failure or a
    ///     cancellation before the commit abandons the session.
    /// </summary>
    /// <param name="progress">The bytes written so far.</param>
    public static async Task InstallAsync(Context context, AvailableUpdate update, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var installer  = context.PackageManager!.PackageInstaller;
        var parameters = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
        parameters.SetAppPackageName(context.PackageName);
        if (update.Size > 0)
            parameters.SetSize(update.Size);

        // Android skips its confirmation only when this app installed the current version itself
        parameters.SetRequireUserAction((int) PackageInstallUserAction.NotRequired);

        var       sessionId = installer.CreateSession(parameters);
        using var session   = installer.OpenSession(sessionId);
        var       committed = false;
        try
        {
            using var       response = await DownloadAsync(update, cancellationToken);
            await using var input    = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using (var output = session.OpenWrite("notes.apk",
                                                        0,
                                                        update.Size > 0
                                                            ? update.Size
                                                            : -1))
            {
                await CopyAsync(input, output, progress, cancellationToken);
                session.Fsync(output);
            }

            var intent = new Intent(context, typeof(InstallResultReceiver));
            var result = PendingIntent.GetBroadcast(context, sessionId, intent, PendingIntentFlags.Mutable | PendingIntentFlags.UpdateCurrent)!;
            session.Commit(result.IntentSender);
            committed = true;
            Log.Info(MainActivity.LogTag, $"Update {update.Version} committed (session {sessionId})");
        }
        finally
        {
            if (!committed)
                session.Abandon();
        }
    }

    // GET …/releases/assets/{id} answers with a redirect to the file, which is fetched without the token
    private static async Task<HttpResponseMessage> DownloadAsync(AvailableUpdate update, CancellationToken cancellationToken)
    {
        using var request  = UpdateChecker.CreateRequest($"{AppSettings.UpdateApiUrl}/repos/{AppSettings.UpdateRepository}/releases/assets/{update.AssetId}", "application/octet-stream");
        var       response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        for (var redirects = 0; IsRedirect(response.StatusCode); redirects++)
        {
            var location = response.Headers.Location;
            response.Dispose();
            if (location is null || redirects == 5)
                throw new HttpRequestException("The download was redirected too often, or without a location.");

            response = await Http.GetAsync(location.IsAbsoluteUri
                                               ? location
                                               : new(new(AppSettings.UpdateApiUrl), location),
                                           HttpCompletionOption.ResponseHeadersRead,
                                           cancellationToken);
        }

        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw new HttpRequestException($"HTTP {(int) status}", null, status);
        }

        return response;
    }

    private static bool IsRedirect(HttpStatusCode status)
        => status is HttpStatusCode.Moved or HttpStatusCode.Found or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static async Task CopyAsync(Stream input, Stream output, IProgress<long> progress, CancellationToken cancellationToken)
    {
        var       buffer = new byte[81920];
        long      total  = 0;
        using var stall  = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            while (true)
            {
                stall.CancelAfter(StallTimeout);
                var read = await input.ReadAsync(buffer, stall.Token);
                if (read == 0)
                    return;

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                total += read;
                progress.Report(total);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The download stalled.");
        }
    }
}