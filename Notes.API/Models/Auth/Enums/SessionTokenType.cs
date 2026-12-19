using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Auth.Enums;

/// <summary>
///     Where a session token came from, which decides the kinds of session it may belong to.
/// </summary>
public enum SessionTokenType
{
    /// <summary>
    ///     The session cookie: <see cref="SessionKind.Web" /> and <see cref="SessionKind.App" />.
    /// </summary>
    Cookie,

    /// <summary>
    ///     A widget's token: <see cref="SessionKind.Device" />.
    /// </summary>
    Device,

    /// <summary>
    ///     An AI app's access token: <see cref="SessionKind.Connector" />.
    /// </summary>
    Connector
}
