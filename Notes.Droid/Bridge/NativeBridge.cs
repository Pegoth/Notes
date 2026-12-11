using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Android.Util;
using Android.Webkit;
using AndroidX.WebKit;
using Object = Java.Lang.Object;
using Uri = Android.Net.Uri;

namespace Notes.Droid.Bridge;

/// <summary>
///     The JS bridge (plan §4.3): <c>window.NotesNative</c> in pages of the server's origin, talking to services/native.ts.
/// </summary>
public sealed class NativeBridge(MainActivity activity, AppSettings settings) : Object, WebViewCompat.IWebMessageListener
{
    public const string ObjectName = "NotesNative";

    // The page's end of the channel. Every page load sends hello with a new one.
    private JavaScriptReplyProxy? replyProxy;

    #region Registration
    /// <summary>
    ///     Injects the bridge into pages of the origin. Call before loading them, and again when the server changes.
    /// </summary>
    public void Register(WebView webView, string origin)
    {
        replyProxy = null;
        if (!WebViewFeature.IsFeatureSupported(WebViewFeature.WebMessageListener))
        {
            Log.Warn(MainActivity.LogTag, "This WebView has no WebMessageListener; the app runs without its bridge.");
            return;
        }

        WebViewCompat.RemoveWebMessageListener(webView, ObjectName);
        WebViewCompat.AddWebMessageListener(webView, ObjectName, new HashSet<string> { origin }, this);
    }
    #endregion

    #region JS to native
    public void OnPostMessage(WebView? view, WebMessageCompat? message, Uri? sourceOrigin, bool isMainFrame, JavaScriptReplyProxy? proxy)
    {
        if (!isMainFrame || proxy is null || message?.Data is not {} data)
            return;

        IncomingMessage? incoming;
        try
        {
            incoming = JsonSerializer.Deserialize(data, NotesJsonContext.Default.IncomingMessage);
        }
        catch (JsonException e)
        {
            Log.Warn(MainActivity.LogTag, $"Invalid bridge message: {e.Message}");
            return;
        }

        switch (incoming?.Type)
        {
            case MessageTypes.Hello:
                replyProxy = proxy;
                Post(new()
                     {
                         AppVersion           = activity.AppVersion,
                         DeviceName           = activity.DeviceName,
                         HasDeviceToken       = settings.HasDeviceToken,
                         WidgetRefreshMinutes = settings.WidgetRefreshMinutes
                     },
                     NotesJsonContext.Default.HelloMessage);

                break;
            case MessageTypes.Theme when incoming.Dark is {} dark:
                settings.IsDarkTheme = dark;
                activity.ApplyTheme();
                break;
            case MessageTypes.Locale when incoming.Locale is "en" or "hu":
                settings.Locale = incoming.Locale;
                activity.ApplyLocale();
                break;
            case MessageTypes.SetWidgetRefresh when incoming.Minutes is {} minutes && AppSettings.WidgetRefreshChoices.Contains(minutes):
                settings.WidgetRefreshMinutes = minutes;
                break;
            case MessageTypes.LoggedIn:
                // The new session cookie must survive the process being killed
                CookieManager.Instance!.Flush();
                break;
            case MessageTypes.ClearDeviceToken:
                settings.ClearDeviceToken();
                break;
            case MessageTypes.OpenNativeSettings:
                activity.OpenSettings();
                break;
            default:
                Log.Debug(MainActivity.LogTag, $"Unhandled bridge message: {incoming?.Type}");
                break;
        }
    }
    #endregion

    #region Native to JS
    /// <summary>
    ///     Asks the page to sync (the app came to the foreground).
    /// </summary>
    public void PostSyncNow()
        => Post(new() { Type = MessageTypes.SyncNow }, NotesJsonContext.Default.SignalMessage);

    private void Post<T>(T message, JsonTypeInfo<T> typeInfo)
        => replyProxy?.PostMessage(JsonSerializer.Serialize(message, typeInfo));
    #endregion
}