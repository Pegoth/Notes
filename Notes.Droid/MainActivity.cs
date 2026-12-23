using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Webkit;
using Android.Window;
using AndroidX.WebKit;
using Java.Util;
using Notes.Droid.Bridge;
using Notes.Droid.Update;
using Notes.Droid.Widgets;
using Notes.Droid.Work;
using _Microsoft.Android.Resource.Designer;
using AndroidSettings = Android.Provider.Settings;
using Object = Java.Lang.Object;
using String = Java.Lang.String;

namespace Notes.Droid;

/// <summary>
///     Hosts the SPA in a WebView.
/// </summary>
[Activity(Name = "link.pegoth.notes.MainActivity",
          Label = "@string/app_name",
          MainLauncher = true,
          Exported = true,
          LaunchMode = LaunchMode.SingleTask,
          WindowSoftInputMode = SoftInput.AdjustResize,
          ConfigurationChanges = ConfigChanges.Orientation
                               | ConfigChanges.ScreenSize
                               | ConfigChanges.SmallestScreenSize
                               | ConfigChanges.ScreenLayout
                               | ConfigChanges.UiMode
                               | ConfigChanges.Keyboard
                               | ConfigChanges.KeyboardHidden
                               | ConfigChanges.Navigation
                               | ConfigChanges.Density
                               | ConfigChanges.Locale
                               | ConfigChanges.LayoutDirection)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = ShareLink.Scheme, DataHost = "open")]
public sealed class MainActivity : Activity
{
    public const string LogTag = "Notes";

    private const int LocalNetworkRequest = 1;

    private AppSettings  settings     = null!;
    private NativeBridge bridge       = null!;
    private WebView      webView      = null!;
    private View         root         = null!;
    private View         statusBar    = null!;
    private View         errorView    = null!;
    private BackCallback backCallback = null!;
    private UpdateFlow   updates      = null!;
    private bool         isBackRegistered;
    private bool         isNoteDialogOpen;
    private bool         hasLoadFailed;
    private bool         clearHistoryOnLoad;

    // The origin the WebView was loaded from; OnResume reloads when the settings changed it
    private string? loadedOrigin;

    // Only the newest load may reach the WebView after it waited for the local network check
    private int loadCount;

    // The page that waits for the answer to the local network permission
    private string? pendingUrl;

    // The sharing link that waits until the app has a server
    private Target? waitingTarget;

    #region Back
    /// <summary>
    ///     Back closes the note dialog while it is open, then goes back in the WebView while it can; otherwise the system handles it and leaves the
    ///     app.
    /// </summary>
    private void UpdateBackCallback()
    {
        var handlesBack = HandlesNoteDialog || webView.CanGoBack();
        if (handlesBack == isBackRegistered)
            return;

        if (handlesBack)
            OnBackInvokedDispatcher.RegisterOnBackInvokedCallback(IOnBackInvokedDispatcher.PriorityDefault, backCallback);
        else
            OnBackInvokedDispatcher.UnregisterOnBackInvokedCallback(backCallback);

        isBackRegistered = handlesBack;
    }

    // The page closes the dialog itself: the history entry that opened it doesn't count for Back when a widget tap pushed it (no user gesture)
    private bool HandlesNoteDialog => isNoteDialogOpen && bridge.IsConnected;

    /// <summary>
    ///     The page reported whether the note dialog is open.
    /// </summary>
    public void SetNoteDialogOpen(bool open)
    {
        isNoteDialogOpen = open;
        UpdateBackCallback();
    }

    private void OnBack()
    {
        if (HandlesNoteDialog)
            bridge.PostBack();
        else
            webView.GoBack();
    }
    #endregion

    #region Theme colours
    // Vuetify's default themes: the app bar is the primary colour, the page the background colour
    private static readonly Color LightBar        = Color.ParseColor("#1867C0");
    private static readonly Color LightBackground = Color.ParseColor("#FFFFFF");
    private static readonly Color DarkBar         = Color.ParseColor("#2196F3");
    private static readonly Color DarkBackground  = Color.ParseColor("#121212");
    #endregion

    #region Bridge data
    public string AppVersion => GetAppVersion(this);

    /// <summary>
    ///     The installed version name, such as 1.4.0.
    /// </summary>
    public static string GetAppVersion(Context context)
        => context.PackageManager!.GetPackageInfo(context.PackageName!, PackageManager.PackageInfoFlags.Of((PackageInfoFlagsLong) 0))!.VersionName ?? "";

    /// <summary>
    ///     Whether the page can use passkeys: the installed WebView knows how to.
    /// </summary>
    public bool SupportsPasskeys { get; private set; }

    // Names the app session and its device sessions in the SPA's Sessions list (at most 100 characters)
    public string DeviceName
    {
        get
        {
            var name = AndroidSettings.Global.GetString(ContentResolver, AndroidSettings.Global.DeviceName);
            if (string.IsNullOrWhiteSpace(name))
                name = $"{Build.Manufacturer} {Build.Model}";

            return name.Length > 100
                       ? name[..100]
                       : name;
        }
    }
    #endregion

    #region Lifecycle
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(ResourceConstant.Layout.activity_main);

        settings     = new(this);
        bridge       = new(this, settings);
        root         = FindViewById(ResourceConstant.Id.root)!;
        statusBar    = FindViewById(ResourceConstant.Id.status_bar_background)!;
        errorView    = FindViewById(ResourceConstant.Id.error_view)!;
        webView      = FindViewById<WebView>(ResourceConstant.Id.web_view)!;
        backCallback = new(this);
        updates      = new(this, settings);

        // Edge to edge: the system bars, the cutout and the keyboard would cover the page
        root.SetOnApplyWindowInsetsListener(new InsetsListener(statusBar));

        FindViewById<Button>(ResourceConstant.Id.error_retry)!.Click    += (_, _) => Retry();
        FindViewById<Button>(ResourceConstant.Id.error_settings)!.Click += (_, _) => OpenSettings();

        ConfigureWebView();
        ApplyTheme();
        ApplyLocale();

        // A restored activity must not open the widget's note or the sharing link again
        LoadServer(savedInstanceState is null
                       ? GetTarget(Intent)
                       : null);

        // The job follows the widgets and the refresh setting, also after an app update
        WidgetScheduler.Update(this);
    }

    // A widget was tapped, or the browser handed a sharing link over, while the activity was running (it is single-task)
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;

        if (GetTarget(intent) is not {} target)
            return;

        if (loadedOrigin is null || loadedOrigin != settings.ServerUrl)
            LoadServer(target);
        else if (IsOfAnotherServer(target, loadedOrigin))
            ShowOtherServer(target.Link!, loadedOrigin);
        else if (!bridge.IsConnected)
            Load(loadedOrigin + GetPath(target));
        else if (target.Link is {} link)
            bridge.PostOpenShare(link.Token);
        else
            bridge.PostOpen(target.Type, target.Id);
    }

    protected override void OnResume()
    {
        base.OnResume();

        if (loadedOrigin != settings.ServerUrl)
            LoadServer(waitingTarget);
        else
            bridge.PostSyncNow();

        // Native, so it also works while the error view shows (OnResume follows OnCreate on a cold start)
        updates.Resume();
    }

    protected override void OnPause()
    {
        base.OnPause();
        CookieManager.Instance!.Flush();
    }

    protected override void OnDestroy()
    {
        bridge.Unregister();
        webView.Destroy();
        base.OnDestroy();
    }
    #endregion

    #region Intents
    // Link is set for openShare, the id for the others
    private readonly record struct Target(string Type, Guid Id, ShareLink? Link = null);

    /// <summary>
    ///     The note or group that a widget opens, or the sharing link of the browser; null for other intents and for the task's first intent relaunched
    ///     from Recents.
    /// </summary>
    private static Target? GetTarget(Intent? intent)
    {
        if (intent is null || intent.Flags.HasFlag(ActivityFlags.LaunchedFromHistory))
            return null;

        if (intent.Action == Intent.ActionView)
            return ShareLink.Parse(intent.GetStringExtra(ShareLink.AddressExtra)) is {} link
                       ? new(MessageTypes.OpenShare, Guid.Empty, link)
                       : null;

        if (Guid.TryParse(intent.GetStringExtra(WidgetIntents.NoteIdExtra), out var noteId))
            return new(MessageTypes.OpenNote, noteId);

        if (Guid.TryParse(intent.GetStringExtra(WidgetIntents.GroupIdExtra), out var groupId))
            return new(MessageTypes.OpenGroup, groupId);

        return null;
    }

    // The SPA's address of a note, a group or a sharing link (the editor follows the note query)
    private static string GetPath(Target? target)
        => target switch
        {
            { Link: {} link }                    => link.Path,
            { Type: MessageTypes.OpenNote } note => $"/?note={note.Id}",
            {} group                             => $"/groups/{group.Id}",
            null                                 => "/"
        };

    // The app knows one server, and is logged in only there
    private static bool IsOfAnotherServer(Target? target, string origin)
        => target?.Link is {} link && link.Server != origin;

    private void ShowOtherServer(ShareLink link, string origin)
        => new AlertDialog.Builder(this).SetTitle(ResourceConstant.String.share_other_server_title)!
                                        .SetMessage(GetString(ResourceConstant.String.share_other_server_text, new String(link.Server), new String(origin)))!
                                        .SetPositiveButton(ResourceConstant.String.close, (_, _) => {})!
                                        .Show();
    #endregion

    #region WebView
    private void ConfigureWebView()
    {
        #if DEBUG
        WebView.SetWebContentsDebuggingEnabled(true);
        #endif

        var webSettings = webView.Settings;
        webSettings.JavaScriptEnabled = true;
        webSettings.DomStorageEnabled = true;

        // Android then gives the page the passkeys of the server's site, once it has checked with the server that this app belongs to it (assetlinks.json)
        SupportsPasskeys = WebViewFeature.IsFeatureSupported(WebViewFeature.WebAuthentication);
        if (SupportsPasskeys)
            WebSettingsCompat.SetWebAuthenticationSupport(webSettings, WebSettingsCompat.WebAuthenticationSupportForApp);

        CookieManager.Instance!.SetAcceptCookie(true);

        webView.SetWebViewClient(new Client(this));
        #if DEBUG
        webView.SetWebChromeClient(new ConsoleClient());
        #endif
    }

    private void LoadServer(Target? target)
    {
        // A build without a default server asks for one: the settings open, and the view behind them leads back there
        if (settings.ServerUrl is not {} origin)
        {
            waitingTarget = target ?? waitingTarget;
            ShowError(ResourceConstant.String.no_server_title, ResourceConstant.String.no_server_text, false);
            OpenSettings();
            return;
        }

        waitingTarget = null;
        if (IsOfAnotherServer(target, origin))
        {
            ShowOtherServer(target!.Value.Link!, origin);
            target = null;
        }

        // The bridge is injected only into pages of this origin, so it is registered before loading
        bridge.Register(webView, origin);
        clearHistoryOnLoad = loadedOrigin is not null;
        loadedOrigin       = origin;
        Load(origin + GetPath(target));
    }

    private void Load(string url)
    {
        hasLoadFailed        = false;
        errorView.Visibility = ViewStates.Gone;
        _                    = LoadAsync(url, ++loadCount);
    }

    // On Android 17 a server on the local network needs the permission first: without it the load only times out
    private async Task LoadAsync(string url, int load)
    {
        var mustRequest = await LocalNetwork.MustRequestAsync(this, url);
        if (load != loadCount)
            return;

        if (!mustRequest)
        {
            webView.LoadUrl(url);
            return;
        }

        // While a request waits for its answer, the answer loads the newest page
        if (pendingUrl is null)
            LocalNetwork.Request(this, LocalNetworkRequest);

        pendingUrl = url;
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode != LocalNetworkRequest || pendingUrl is not {} url)
            return;

        pendingUrl = null;
        if (LocalNetwork.IsAllowed(this))
            Load(url);
        else
        {
            Log.Warn(LogTag, "The local network permission was denied");
            hasLoadFailed = true;
            ShowError(ResourceConstant.String.error_title, ResourceConstant.String.local_network_text, true);
        }
    }

    private void Retry()
    {
        if (loadedOrigin is null || loadedOrigin != settings.ServerUrl)
            LoadServer(waitingTarget);
        else
            Load(webView.Url is {} url && IsAppUrl(url)
                     ? url
                     : loadedOrigin + "/");
    }

    private bool IsAppUrl(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.GetLeftPart(UriPartial.Authority) == loadedOrigin;

    private void OnLoadFailed(string? description)
    {
        Log.Warn(LogTag, $"Main frame failed to load: {description}");
        hasLoadFailed = true;
        ShowError(ResourceConstant.String.error_title, ResourceConstant.String.error_text, true);
    }

    private void OnLoadFinished()
    {
        if (!hasLoadFailed)
            errorView.Visibility = ViewStates.Gone;

        // Back must not return to the previous server's pages
        if (clearHistoryOnLoad)
        {
            clearHistoryOnLoad = false;
            webView.ClearHistory();
            UpdateBackCallback();
        }
    }

    private void ShowError(int title, int text, bool canRetry)
    {
        // Set here, so they follow the app's language even after it changed
        var retry = FindViewById<Button>(ResourceConstant.Id.error_retry)!;
        FindViewById<TextView>(ResourceConstant.Id.error_title)!.SetText(title);
        FindViewById<TextView>(ResourceConstant.Id.error_text)!.SetText(text);
        retry.SetText(ResourceConstant.String.retry);
        retry.Visibility = canRetry
                               ? ViewStates.Visible
                               : ViewStates.Gone;

        FindViewById<Button>(ResourceConstant.Id.error_settings)!.SetText(ResourceConstant.String.settings);
        errorView.Visibility = ViewStates.Visible;
    }
    #endregion

    #region Called by the bridge
    /// <summary>
    ///     Follows the SPA's theme: the night mode of the native views, and the colours behind the system bars.
    /// </summary>
    public void ApplyTheme()
    {
        var isDark = settings.IsDark(this);
        if (settings.IsDarkTheme is {} dark)
            ((UiModeManager) GetSystemService(UiModeService)!).SetApplicationNightMode(dark
                                                                                           ? (int) UiNightMode.Yes
                                                                                           : (int) UiNightMode.No);

        var background = isDark
                             ? DarkBackground
                             : LightBackground;

        statusBar.SetBackgroundColor(isDark
                                         ? DarkBar
                                         : LightBar);

        root.SetBackgroundColor(background);
        webView.SetBackgroundColor(background);
        errorView.SetBackgroundColor(background); // Covers the WebView's own error page

        var errorTextColor = isDark
                                 ? Color.White
                                 : Color.Black;

        FindViewById<TextView>(ResourceConstant.Id.error_title)!.SetTextColor(errorTextColor);
        FindViewById<TextView>(ResourceConstant.Id.error_text)!.SetTextColor(errorTextColor);

        // Light icons on the app bar colour; dark navigation bar icons on a light page
        Window!.InsetsController!.SetSystemBarsAppearance(isDark
                                                              ? 0
                                                              : (int) WindowInsetsControllerAppearance.LightNavigationBars,
                                                          (int) (WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars));
    }

    /// <summary>
    ///     Follows the SPA's language: the native views use it as the app language.
    /// </summary>
    public void ApplyLocale()
    {
        if (settings.Locale is not {} locale)
            return;

        var localeManager = (LocaleManager) GetSystemService(LocaleService)!;
        if (localeManager.ApplicationLocales.ToLanguageTags() != locale)
            localeManager.ApplicationLocales = new(Locale.ForLanguageTag(locale));
    }

    public void OpenSettings()
        => StartActivity(new Intent(this, typeof(SettingsActivity)));
    #endregion

    #region Nested classes
    private sealed class Client(MainActivity activity) : WebViewClient
    {
        // Pages of the server stay in the WebView; every other link opens in the browser
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var url = request?.Url?.ToString();
            if (url is null || !request!.IsForMainFrame || activity.IsAppUrl(url))
                return false;

            LinkOpener.Open(activity, url);
            return true;
        }

        // The new page says hello again; until then, widget taps load their address
        public override void OnPageStarted(WebView? view, string? url, Bitmap? favicon)
        {
            activity.bridge.Disconnect();
            activity.SetNoteDialogOpen(false);
        }

        public override void OnPageFinished(WebView? view, string? url)
            => activity.OnLoadFinished();

        public override void OnReceivedError(WebView? view, IWebResourceRequest? request, WebResourceError? error)
        {
            if (request?.IsForMainFrame == true)
                activity.OnLoadFailed(error?.Description);
        }

        // Without the service worker, a proxy's error page would be shown instead of the app
        public override void OnReceivedHttpError(WebView? view, IWebResourceRequest? request, WebResourceResponse? errorResponse)
        {
            if (request?.IsForMainFrame == true && errorResponse?.StatusCode >= 500)
                activity.OnLoadFailed($"HTTP {errorResponse.StatusCode}");
        }

        // Also called for the SPA's pushState and replaceState
        public override void DoUpdateVisitedHistory(WebView? view, string? url, bool isReload)
            => activity.UpdateBackCallback();
    }

    private sealed class BackCallback(MainActivity activity) : Object, IOnBackInvokedCallback
    {
        public void OnBackInvoked()
            => activity.OnBack();
    }

    private sealed class InsetsListener(View statusBar) : Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View view, WindowInsets insets)
        {
            var bars = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
            view.SetPadding(bars.Left, 0, bars.Right, bars.Bottom);

            // The status bar area shows the app bar colour
            statusBar.LayoutParameters!.Height = bars.Top;
            statusBar.RequestLayout();
            return WindowInsets.Consumed!;
        }
    }

    #if DEBUG

    // Forwards the page's console to logcat (adb logcat -s Notes:V WebConsole:V)
    private sealed class ConsoleClient : WebChromeClient
    {
        public override bool OnConsoleMessage(ConsoleMessage? consoleMessage)
        {
            if (consoleMessage is null)
                return false;

            var text = $"{consoleMessage.Message()} ({consoleMessage.SourceId()}:{consoleMessage.LineNumber()})";
            if (consoleMessage.InvokeMessageLevel() == ConsoleMessage.MessageLevel.Error)
                Log.Error("WebConsole", text);
            else if (consoleMessage.InvokeMessageLevel() == ConsoleMessage.MessageLevel.Warning)
                Log.Warn("WebConsole", text);
            else
                Log.Info("WebConsole", text);

            return true;
        }
    }
    #endif
    #endregion
}