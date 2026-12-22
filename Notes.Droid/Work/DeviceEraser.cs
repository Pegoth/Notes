using Android.Content;
using Android.Util;
using Notes.Droid.Widgets;

namespace Notes.Droid.Work;

/// <summary>
///     The user asked on another device to delete the notes on this one.
/// </summary>
public static class DeviceEraser
{
    private const int ConfirmAttempts = 3;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>
    ///     Resets the app like "Clear storage" in Android's settings: the web app's notes and login, the widgets' data and the server's address. That ends the
    ///     process, so the widgets are signed out and the server is told before it. It happens also when the server can't be told.
    /// </summary>
    public static async Task EraseAsync(Context context)
    {
        var settings = new AppSettings(context);
        var token    = settings.DeviceToken;
        var server   = settings.ServerUrl;

        settings.ClearDeviceToken();
        await WidgetCache.ClearAsync(context);
        await WidgetRenderer.UpdateAllAsync(context);

        // Nothing changes when the page has confirmed it already
        if (token is not null && server is not null)
            await ConfirmAsync(server, token);

        Log.Info(MainActivity.LogTag, "Erasing the app's data, as asked on another device.");
        if (!((ActivityManager) context.GetSystemService(Context.ActivityService)!).ClearApplicationUserData())
            Log.Error(MainActivity.LogTag, "Android refused to clear the app's data.");
    }

    private static async Task ConfirmAsync(string server, string token)
    {
        for (var attempt = 1; attempt <= ConfirmAttempts; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{server}/api/Auth/Erased");
                request.Headers.Authorization = new("Device", token);
                using var response = await Http.SendAsync(request);
                if (response.IsSuccessStatusCode)
                    return;

                Log.Warn(MainActivity.LogTag, $"Confirming the erase: HTTP {(int) response.StatusCode}");
            }
            catch (Exception e)
            {
                Log.Warn(MainActivity.LogTag, $"Confirming the erase failed: {e.Message}");
            }

            if (attempt < ConfirmAttempts)
                await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}