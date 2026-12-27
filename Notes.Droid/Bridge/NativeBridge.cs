using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Android.Util;
using Android.Webkit;
using AndroidX.WebKit;
using Notes.Droid.Widgets;
using Notes.Droid.Work;
using Object = Java.Lang.Object;
using Uri = Android.Net.Uri;

namespace Notes.Droid.Bridge;

/// <summary>
///     The JS bridge: <c>window.NotesNative</c> in pages of the server's origin, talking to services/native.ts.
/// </summary>
public sealed class NativeBridge(MainActivity activity, AppSettings settings) : Object, WebViewCompat.IWebMessageListener
{
    public const string ObjectName = "NotesNative";

    /// <summary>
    ///     The bridge of the running activity, for the refresh job.
    /// </summary>
    public static NativeBridge? Current { get; private set; }

    /// <summary>
    ///     Whether the page has said hello since it loaded, so it can take messages.
    /// </summary>
    public bool IsConnected => replyProxy is not null;

    // The page's end of the channel. Every page load sends hello with a new one. Used on the UI thread only.
    private JavaScriptReplyProxy? replyProxy;

    // Messages are handled in order, off the UI thread: a snapshot can be large
    private Task queue = Task.CompletedTask;

    #region Registration
    /// <summary>
    ///     Injects the bridge into pages of the origin. Call before loading them, and again when the server changes.
    /// </summary>
    public void Register(WebView webView, string origin)
    {
        Current    = this;
        replyProxy = null;
        if (!WebViewFeature.IsFeatureSupported(WebViewFeature.WebMessageListener))
        {
            Log.Warn(MainActivity.LogTag, "This WebView has no WebMessageListener; the app runs without its bridge.");
            return;
        }

        WebViewCompat.RemoveWebMessageListener(webView, ObjectName);
        WebViewCompat.AddWebMessageListener(webView, ObjectName, new HashSet<string> { origin }, this);
    }

    /// <summary>
    ///     A new page is loading: it says hello again when it's ready.
    /// </summary>
    public void Disconnect()
        => replyProxy = null;

    public void Unregister()
    {
        if (Current == this)
            Current = null;

        replyProxy = null;
    }
    #endregion

    #region JS to native
    public void OnPostMessage(WebView? view, WebMessageCompat? message, Uri? sourceOrigin, bool isMainFrame, JavaScriptReplyProxy? proxy)
    {
        if (!isMainFrame || proxy is null || message?.Data is not {} data)
            return;

        queue = queue.ContinueWith(_ => HandleAsync(data, proxy), TaskScheduler.Default).Unwrap();
    }

    private async Task HandleAsync(string data, JavaScriptReplyProxy proxy)
    {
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

        try
        {
            switch (incoming?.Type)
            {
                case MessageTypes.Hello:
                    var hello = new HelloMessage
                    {
                        AppVersion           = activity.AppVersion,
                        DeviceName           = activity.DeviceName,
                        HasDeviceToken       = settings.HasDeviceToken,
                        WidgetRefreshMinutes = settings.WidgetRefreshMinutes,
                        SupportsPasskeys     = activity.SupportsPasskeys
                    };

                    activity.RunOnUiThread(() =>
                    {
                        replyProxy = proxy;
                        Post(hello, NotesJsonContext.Default.HelloMessage);
                    });

                    break;
                case MessageTypes.Snapshot when incoming.Data is {} snapshot:
                    // The app's own data is the newest: the widgets show it at once
                    await WidgetCache.WriteSnapshotAsync(activity, snapshot, incoming.Pending ?? false);
                    await WidgetRenderer.UpdateAllAsync(activity);
                    break;
                case MessageTypes.SetDeviceToken when incoming is { SessionId: {} sessionId, Token: { Length: > 0 } token }:
                    settings.SetDeviceToken(sessionId, token);
                    await WidgetRenderer.UpdateAllAsync(activity);
                    if (await WidgetCache.ReadAsync(activity) is null)
                        WidgetScheduler.RefreshNow(activity);

                    break;
                case MessageTypes.ClearDeviceToken:
                    // Logout: the widgets forget the user's data
                    settings.ClearDeviceToken();
                    await WidgetCache.ClearAsync(activity);
                    await WidgetRenderer.UpdateAllAsync(activity);
                    break;
                case MessageTypes.EraseDevice:
                    await DeviceEraser.EraseAsync(activity);
                    break;
                case MessageTypes.Theme when incoming.Dark is {} dark:
                    var themeChanged = settings.IsDarkTheme != dark;
                    settings.IsDarkTheme = dark;
                    activity.RunOnUiThread(activity.ApplyTheme);
                    if (themeChanged)
                        await WidgetRenderer.UpdateAllAsync(activity);

                    break;
                case MessageTypes.Locale when incoming.Locale is "en" or "hu":
                    var localeChanged = settings.Locale != incoming.Locale;
                    settings.Locale = incoming.Locale;
                    activity.RunOnUiThread(activity.ApplyLocale);
                    if (localeChanged)
                        await WidgetRenderer.UpdateAllAsync(activity);

                    break;
                case MessageTypes.NotesView when incoming.View is {} view:
                    // On a phone the dashboard view shows cards too
                    var isContinuous = view == "continuous";
                    var viewChanged  = settings.IsContinuousView != isContinuous;
                    settings.IsContinuousView = isContinuous;
                    if (viewChanged)
                        await WidgetRenderer.UpdateAllAsync(activity);

                    break;
                case MessageTypes.SetWidgetRefresh when incoming.Minutes is {} minutes && AppSettings.WidgetRefreshChoices.Contains(minutes):
                    settings.WidgetRefreshMinutes = minutes;
                    WidgetScheduler.Update(activity);
                    break;
                case MessageTypes.LoggedIn:
                    // The new session cookie must survive the process being killed
                    CookieManager.Instance!.Flush();
                    break;
                case MessageTypes.OpenNativeSettings:
                    activity.RunOnUiThread(activity.OpenSettings);
                    break;
                case MessageTypes.NoteDialog when incoming.Open is {} open:
                    activity.RunOnUiThread(() => activity.SetNoteDialogOpen(open));
                    break;
                case MessageTypes.OpenLink when incoming.Address is {} address:
                    activity.RunOnUiThread(() => LinkOpener.Open(activity, address));
                    break;
                default:
                    Log.Debug(MainActivity.LogTag, $"Unhandled bridge message: {incoming?.Type}");
                    break;
            }
        }
        catch (Exception e)
        {
            Log.Error(MainActivity.LogTag, $"Bridge message {incoming?.Type} failed: {e}");
        }
    }
    #endregion

    #region Native to JS
    /// <summary>
    ///     Asks the page to sync (the app came to the foreground).
    /// </summary>
    public void PostSyncNow()
        => Post(new() { Type = MessageTypes.SyncNow }, NotesJsonContext.Default.SignalMessage);

    /// <summary>
    ///     Opens a note or group in the loaded page (a widget was tapped).
    /// </summary>
    public void PostOpen(string type, Guid id)
        => Post(new()
                {
                    Type = type,
                    Id   = id
                },
                NotesJsonContext.Default.OpenMessage);

    /// <summary>
    ///     Opens a sharing link in the loaded page.
    /// </summary>
    public void PostOpenShare(string token)
        => Post(new() { Token = token }, NotesJsonContext.Default.OpenShareMessage);

    /// <summary>
    ///     Back while the note dialog is open: the page closes it.
    /// </summary>
    public void PostBack()
        => Post(new() { Type = MessageTypes.Back }, NotesJsonContext.Default.SignalMessage);

    /// <summary>
    ///     The server refused the widgets' token: the page mints a new one. From any thread.
    /// </summary>
    public void PostDeviceTokenInvalid()
        => activity.RunOnUiThread(() => Post(new() { Type = MessageTypes.DeviceTokenInvalid }, NotesJsonContext.Default.SignalMessage));

    // On the UI thread
    private void Post<T>(T message, JsonTypeInfo<T> typeInfo)
        => replyProxy?.PostMessage(JsonSerializer.Serialize(message, typeInfo));
    #endregion
}