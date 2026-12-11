namespace Notes.Droid.Bridge;

/// <summary>
///     The message types of the JS bridge (plan §4.3, services/native.ts).
/// </summary>
public static class MessageTypes
{
    #region Native to JS
    public const string SyncNow = "syncNow";
    #endregion

    #region JS to native
    public const string Hello              = "hello";
    public const string Theme              = "theme";
    public const string Locale             = "locale";
    public const string SetWidgetRefresh   = "setWidgetRefresh";
    public const string LoggedIn           = "loggedIn";
    public const string ClearDeviceToken   = "clearDeviceToken";
    public const string OpenNativeSettings = "openNativeSettings";
    #endregion
}

/// <summary>
///     A message from the SPA. Only the fields of its type are set.
/// </summary>
public sealed class IncomingMessage
{
    public required string Type { get; set; }

    // theme
    public bool? Dark { get; set; }

    // locale
    public string? Locale { get; set; }

    // setWidgetRefresh
    public int? Minutes { get; set; }
}

/// <summary>
///     The answer to the SPA's hello.
/// </summary>
public sealed class HelloMessage
{
    public string Type { get; set; } = MessageTypes.Hello;

    public required string AppVersion { get; set; }

    public required string DeviceName { get; set; }

    public required bool HasDeviceToken { get; set; }

    public required int WidgetRefreshMinutes { get; set; }
}

/// <summary>
///     A message without data (syncNow).
/// </summary>
public sealed class SignalMessage
{
    public required string Type { get; set; }
}