namespace Notes.API.Authentication;

public static class SessionSchemes
{
    /// <summary>
    ///     Web and app sessions, read from the session cookie. The default scheme.
    /// </summary>
    public const string Session = nameof(Session);

    /// <summary>
    ///     Widget device sessions, read from <c>Authorization: Device &lt;token&gt;</c>.
    /// </summary>
    public const string Device = nameof(Device);
}