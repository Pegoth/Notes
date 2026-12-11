using System.Reflection;
using Android.Content;
using Android.Content.Res;
using Notes.Droid.Widgets;

namespace Notes.Droid;

/// <summary>
///     The app's settings and native state, in private SharedPreferences.
/// </summary>
public sealed class AppSettings(Context context)
{
    // Keeps the device token's compare-and-clear atomic between the refresh job and the bridge
    private static readonly Lock TokenLock = new();

    private readonly ISharedPreferences preferences = context.GetSharedPreferences("settings", FileCreationMode.Private)!;

    private static class Keys
    {
        public const string ServerUrl            = nameof(ServerUrl);
        public const string WidgetRefreshMinutes = nameof(WidgetRefreshMinutes);
        public const string IsDarkTheme          = nameof(IsDarkTheme);
        public const string Locale               = nameof(Locale);
        public const string DeviceToken          = nameof(DeviceToken);
        public const string DeviceSessionId      = nameof(DeviceSessionId);

        // The group or note a widget shows, per widget id
        public static string WidgetTarget(int widgetId)
            => $"{nameof(WidgetTarget)}.{widgetId}";
    }

    #region Constants
    public const int DefaultWidgetRefreshMinutes = 30;

    // The widget refresh intervals the SPA offers; 0 is off
    public static readonly int[] WidgetRefreshChoices = [0, 15, 30, 60, 120, 360];

    /// <summary>
    ///     The server the app opens until the user sets another one: the csproj's NotesServerUrl (the Vite dev server in Debug).
    /// </summary>
    public static readonly string DefaultServerUrl = typeof(AppSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                                                                        .Single(attribute => attribute.Key == "NotesServerUrl")
                                                                        .Value!;
    #endregion

    #region Settings
    /// <summary>
    ///     The origin of the server, without a trailing slash.
    /// </summary>
    public string ServerUrl => preferences.GetString(Keys.ServerUrl, null) ?? DefaultServerUrl;

    public int WidgetRefreshMinutes
    {
        get => preferences.GetInt(Keys.WidgetRefreshMinutes, DefaultWidgetRefreshMinutes);
        set => Edit(editor => editor.PutInt(Keys.WidgetRefreshMinutes, value));
    }

    /// <summary>
    ///     The SPA's theme, null until it reported one.
    /// </summary>
    public bool? IsDarkTheme
    {
        get
            => preferences.Contains(Keys.IsDarkTheme)
                   ? preferences.GetBoolean(Keys.IsDarkTheme, false)
                   : null;

        set
            => Edit(editor => value is {} dark
                                  ? editor.PutBoolean(Keys.IsDarkTheme, dark)
                                  : editor.Remove(Keys.IsDarkTheme));
    }

    /// <summary>
    ///     The SPA's language (en or hu), null until it reported one.
    /// </summary>
    public string? Locale
    {
        get => preferences.GetString(Keys.Locale, null);
        set => Edit(editor => editor.PutString(Keys.Locale, value));
    }

    /// <summary>
    ///     The token of the widgets' read-only device session; null when the widgets are signed out.
    /// </summary>
    public string? DeviceToken => preferences.GetString(Keys.DeviceToken, null);

    public bool HasDeviceToken => DeviceToken is not null;
    #endregion

    #region Widget targets
    /// <summary>
    ///     The group or note a Group or Single note widget shows; null until it is configured.
    /// </summary>
    public Guid? GetWidgetTarget(int widgetId)
        => Guid.TryParse(preferences.GetString(Keys.WidgetTarget(widgetId), null), out var id)
               ? id
               : null;

    public void SetWidgetTarget(int widgetId, Guid id)
        => Edit(editor => editor.PutString(Keys.WidgetTarget(widgetId), id.ToString()));

    public void RemoveWidgetTargets(IEnumerable<int> widgetIds)
        => Edit(editor =>
        {
            foreach (var widgetId in widgetIds)
                editor.Remove(Keys.WidgetTarget(widgetId));

            return editor;
        });
    #endregion

    #region Methods
    /// <summary>
    ///     The SPA's theme, or the system's until the SPA reported one.
    /// </summary>
    public bool IsDark(Context current)
        => IsDarkTheme ?? (current.Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;

    /// <summary>
    ///     Points the app at another server: the device token and the widgets' data belong to the old one.
    /// </summary>
    public async Task ChangeServerUrlAsync(string url)
    {
        Edit(editor => url == DefaultServerUrl
                           ? editor.Remove(Keys.ServerUrl)
                           : editor.PutString(Keys.ServerUrl, url));

        ClearDeviceToken();
        await WidgetCache.ClearAsync(context);
        await WidgetRenderer.UpdateAllAsync(context);
    }

    public void SetDeviceToken(long sessionId, string token)
    {
        lock (TokenLock)
        {
            Edit(editor => editor.PutString(Keys.DeviceToken, token)!.PutLong(Keys.DeviceSessionId, sessionId));
        }
    }

    public void ClearDeviceToken()
    {
        lock (TokenLock)
        {
            Edit(editor => editor.Remove(Keys.DeviceToken)!.Remove(Keys.DeviceSessionId));
        }
    }

    /// <summary>
    ///     The server refused this token: forgets it, unless the SPA stored a newer one meanwhile.
    /// </summary>
    /// <returns>Whether the token was forgotten.</returns>
    public bool ClearDeviceToken(string token)
    {
        lock (TokenLock)
        {
            if (DeviceToken != token)
                return false;

            Edit(editor => editor.Remove(Keys.DeviceToken)!.Remove(Keys.DeviceSessionId));
            return true;
        }
    }

    /// <summary>
    ///     The server origin of an address the user typed, or null when it isn't an http(s) address without a path.
    /// </summary>
    public static string? NormalizeServerUrl(string? input)
    {
        if (!Uri.TryCreate(input?.Trim(), UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme is not ("http" or "https") || uri.Host.Length == 0 || uri.UserInfo.Length > 0 || uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return null;

        return uri.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>
    ///     Plain http is allowed only for the dev servers (network_security_config.xml).
    /// </summary>
    public static bool IsCleartextAllowed(string url)
        => !url.StartsWith("http:", StringComparison.Ordinal) || new Uri(url).Host is "localhost" or "127.0.0.1";

    private void Edit(Func<ISharedPreferencesEditor, ISharedPreferencesEditor?> change)
    {
        var editor = preferences.Edit()!;
        change(editor);
        editor.Apply();
    }
    #endregion
}