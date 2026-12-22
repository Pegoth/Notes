using System.Net;
using System.Text.Json;
using Android.App.Job;
using Android.Content;
using Android.Util;
using Notes.Droid.Bridge;
using Notes.Droid.Widgets;
using IOException = Java.IO.IOException;

namespace Notes.Droid.Work;

/// <summary>
///     Fetches GET /api/Widget with the device token and re-renders the widgets when the data changed.
/// </summary>
[Service(Name = "link.pegoth.notes.work.WidgetRefreshJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)]
public sealed class WidgetRefreshJob : JobService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    // The running jobs (the periodic and the one-shot job can overlap)
    private readonly Dictionary<int, CancellationTokenSource> running = [];

    public override bool OnStartJob(JobParameters? parameters)
    {
        if (parameters is null)
            return false;

        var cancellation = new CancellationTokenSource();
        lock (running)
        {
            running[parameters.JobId] = cancellation;
        }

        Task.Run(async () =>
        {
            var reschedule = false;
            try
            {
                reschedule = await RefreshAsync(this, cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // OnStopJob asked the system to run it again
                return;
            }
            catch (Exception e)
            {
                Log.Error(MainActivity.LogTag, $"Widget refresh failed: {e}");
            }
            finally
            {
                lock (running)
                {
                    running.Remove(parameters.JobId);
                }
            }

            JobFinished(parameters, reschedule);
        });

        return true;
    }

    // The system stopped the job (a constraint went away): it runs again later
    public override bool OnStopJob(JobParameters? parameters)
    {
        lock (running)
        {
            if (parameters is not null && running.Remove(parameters.JobId, out var cancellation))
                cancellation.Cancel();
        }

        return true;
    }

    /// <summary>
    ///     One refresh.
    /// </summary>
    /// <returns>Whether to try again later: only after network errors and 5xx.</returns>
    private static async Task<bool> RefreshAsync(Context context, CancellationToken cancellationToken)
    {
        var settings = new AppSettings(context);
        if (settings.DeviceToken is not {} token || settings.ServerUrl is not {} server)
            return false;

        var cache = await WidgetCache.ReadAsync(context);

        using var request = new HttpRequestMessage(HttpMethod.Get, $"{server}/api/Widget");
        request.Headers.Authorization = new("Device", token);
        if (cache is not null)
            request.Headers.IfNoneMatch.Add(new($"\"{cache.Revision}\""));

        HttpResponseMessage response;
        try
        {
            response = await Http.SendAsync(request, cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or IOException)
        {
            Log.Info(MainActivity.LogTag, $"Widget refresh: the server didn't answer: {e.Message}");
            return true;
        }

        using (response)
        {
            Log.Debug(MainActivity.LogTag, $"Widget refresh: HTTP {(int) response.StatusCode}");
            switch (response.StatusCode)
            {
                case HttpStatusCode.NotModified:
                    return false;
                case HttpStatusCode.OK:
                    WidgetResponse? data;
                    try
                    {
                        data = await response.Content.ReadFromJsonAsync(NotesJsonContext.Default.WidgetResponse, cancellationToken);
                    }
                    catch (JsonException e)
                    {
                        Log.Warn(MainActivity.LogTag, $"Widget refresh: invalid response: {e.Message}");
                        return false;
                    }

                    // Unless the app's data is newer (it has changes to push)
                    if (data is not null && await WidgetCache.WriteServerAsync(context, data))
                        await WidgetRenderer.UpdateAllAsync(context);

                    return false;
                case HttpStatusCode.Unauthorized when await IsDeviceErasedAsync(response, cancellationToken):
                    await DeviceEraser.EraseAsync(context);
                    return false;
                case HttpStatusCode.Unauthorized:
                    // The device session was revoked or expired: the widgets show the signed-out state until the app mints a new token
                    if (settings.ClearDeviceToken(token))
                    {
                        await WidgetRenderer.UpdateAllAsync(context);
                        NativeBridge.Current?.PostDeviceTokenInvalid();
                    }

                    return false;
                default:
                    return (int) response.StatusCode >= 500;
            }
        }
    }

    private static async Task<bool> IsDeviceErasedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync(NotesJsonContext.Default.ErrorResponse, cancellationToken);
            return error?.Code == ErrorResponse.DeviceErased;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}