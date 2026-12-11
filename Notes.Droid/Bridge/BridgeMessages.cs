using Notes.Droid.Widgets;

namespace Notes.Droid.Bridge;

/// <summary>
///     The message types of the JS bridge (plan §4.3, services/native.ts).
/// </summary>
public static class MessageTypes
{
    #region Native to JS
    public const string SyncNow            = "syncNow";
    public const string OpenNote           = "openNote";
    public const string OpenGroup          = "openGroup";
    public const string DeviceTokenInvalid = "deviceTokenInvalid";
    public const string Back               = "back";
    #endregion

    #region JS to native
    public const string Hello              = "hello";
    public const string Snapshot           = "snapshot";
    public const string SetDeviceToken     = "setDeviceToken";
    public const string ClearDeviceToken   = "clearDeviceToken";
    public const string Theme              = "theme";
    public const string Locale             = "locale";
    public const string SetWidgetRefresh   = "setWidgetRefresh";
    public const string LoggedIn           = "loggedIn";
    public const string OpenNativeSettings = "openNativeSettings";
    public const string NoteDialog         = "noteDialog";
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

    // setWidgetRefresh
    public int? Minutes { get; set; }

    // noteDialog
    public bool? Open { get; set; }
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
///     A message without data (syncNow, deviceTokenInvalid, back).
/// </summary>
public sealed class SignalMessage
{
    public required string Type { get; set; }
}