using Notes.Droid.Widgets;

namespace Notes.Droid.Bridge;

/// <summary>
///     The message types of the JS bridge (services/native.ts).
/// </summary>
public static class MessageTypes
{
    #region Native to JS
    public const string SyncNow            = "syncNow";
    public const string OpenNote           = "openNote";
    public const string OpenGroup          = "openGroup";
    public const string OpenShare          = "openShare";
    public const string DeviceTokenInvalid = "deviceTokenInvalid";
    public const string Back               = "back";
    #endregion

    #region JS to native
    public const string Hello              = "hello";
    public const string Snapshot           = "snapshot";
    public const string SetDeviceToken     = "setDeviceToken";
    public const string ClearDeviceToken   = "clearDeviceToken";
    public const string EraseDevice        = "eraseDevice";
    public const string Theme              = "theme";
    public const string Locale             = "locale";
    public const string NotesView          = "notesView";
    public const string SetWidgetRefresh   = "setWidgetRefresh";
    public const string LoggedIn           = "loggedIn";
    public const string OpenNativeSettings = "openNativeSettings";
    public const string NoteDialog         = "noteDialog";
    public const string OpenLink           = "openLink";
    #endregion
}

/// <summary>
///     A message from the SPA. Only the fields of its type are set.
/// </summary>
public sealed class IncomingMessage
{
    public required string Type { get; set; }

    // snapshot: the local data in the shape of GET /api/Widget, and whether the server still lacks local changes
    public WidgetResponse? Data { get; set; }

    public bool? Pending { get; set; }

    // setDeviceToken
    public long? SessionId { get; set; }

    public string? Token { get; set; }

    // theme
    public bool? Dark { get; set; }

    // locale
    public string? Locale { get; set; }

    // notesView: card, continuous or dashboard
    public string? View { get; set; }

    // setWidgetRefresh
    public int? Minutes { get; set; }

    // noteDialog
    public bool? Open { get; set; }

    // openLink
    public string? Address { get; set; }
}

/// <summary>
///     The answer to the SPA's hello.
/// </summary>
public sealed class HelloMessage
{
    public string Type { get; set; } = MessageTypes.Hello;

    public required string AppVersion { get; set; }

    public required string DeviceName { get; set; }

    // False also after the server refused the token: the SPA then mints a new one
    public required bool HasDeviceToken { get; set; }

    public required int WidgetRefreshMinutes { get; set; }

    // The app takes openLink (since 1.6.0). Without it the SPA leaves its links to the WebView, which keeps those of the server inside the app.
    public bool OpensLinks { get; set; } = true;

    // The app takes eraseDevice (since 1.6.0). Without it the SPA only signs the widgets out.
    public bool ErasesDevice { get; set; } = true;

    // The page can use passkeys (since 1.7.0): false when the WebView is too old. Without it the SPA doesn't offer them.
    public required bool SupportsPasskeys { get; set; }

    // The widgets follow notesView (since 1.9.0). Without it Settings doesn't say so.
    public bool WidgetsFollowView { get; set; } = true;
}

/// <summary>
///     openNote and openGroup (a widget was tapped).
/// </summary>
public sealed class OpenMessage
{
    public required string Type { get; set; }

    public required Guid Id { get; set; }
}

/// <summary>
///     openShare (the browser handed a sharing link over).
/// </summary>
public sealed class OpenShareMessage
{
    public string Type { get; set; } = MessageTypes.OpenShare;

    public required string Token { get; set; }
}

/// <summary>
///     A message without data (syncNow, deviceTokenInvalid, back).
/// </summary>
public sealed class SignalMessage
{
    public required string Type { get; set; }
}