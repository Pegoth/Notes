using System.Reflection;
using Android.Content;
using Android.Content.Res;

namespace Notes.Droid;

/// <summary>
///     The app's settings and native state, in private SharedPreferences.
/// </summary>
public sealed class AppSettings(Context context)
{
    private readonly ISharedPreferences preferences = context.GetSharedPreferences("settings", FileCreationMode.Private)!;

    private static class Keys
    {
        public const string ServerUrl            = nameof(ServerUrl);
        public const string WidgetRefreshMinutes = nameof(WidgetRefreshMinutes);
        public const string IsDarkTheme          = nameof(IsDarkTheme);
        public const string Locale               = nameof(Locale);
        public const string DeviceToken          = nameof(DeviceToken);
        public const string DeviceSessionId      = nameof(DeviceSessionId);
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

    // The widgets' read-only device session (P10 creates it)
    public bool HasDeviceToken => preferences.Contains(Keys.DeviceToken);
    #endregion

    #region Methods
    /// <summary>
    ///     The SPA's theme, or the system's until the SPA reported one.
    /// </summary>
    public bool IsDark(Context current)
        => IsDarkTheme ?? (current.Resources!.Configuration!.UiMode & UiMode.NightMask) == UiMode.NightYes;

    /// <summary>
    ///     Points the app at another server: the device token belongs to the old one.
    /// </summary>
    public void ChangeServerUrl(string url)
    {
        Edit(editor => url == DefaultServerUrl
                           ? editor.Remove(Keys.ServerUrl)
                           : editor.PutString(Keys.ServerUrl, url));

        ClearDeviceToken();
    }

    public void ClearDeviceToken()
        => Edit(editor => editor.Remove(Keys.DeviceToken)!.Remove(Keys.DeviceSessionId));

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