using System.Text.RegularExpressions;

namespace Notes.Droid;

/// <summary>
///     A link that shares a note with users of a server, as the web app's button "Open in the Notes app" hands it over (<c>utils/shareLink.ts</c>).
///     Any website can start the app with one, so nothing but a server's origin and a well-formed token is taken from it.
/// </summary>
public sealed partial record ShareLink(string Server, string Token)
{
    /// <summary>
    ///     The app's own scheme, which opens it from the browser. Links of the web can't: the app would have to name the server when it is built.
    /// </summary>
    public const string Scheme = "link.pegoth.notes";

    /// <summary>
    ///     The extra of the intent that holds the link's address.
    /// </summary>
    public const string AddressExtra = "link";

    /// <summary>
    ///     The page that accepts the link, on its own server.
    /// </summary>
    public string Path => $"/share#{Token}";

    /// <summary>
    ///     Null when the address isn't one of a sharing link. The server is in the form of <c>AppSettings.ServerUrl</c>.
    /// </summary>
    public static ShareLink? Parse(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme is not ("http" or "https") || uri.Host.Length == 0 || uri.UserInfo.Length > 0 || uri.AbsolutePath != "/share" || uri.Query.Length > 0)
            return null;

        return TokenRegex().IsMatch(uri.Fragment)
                   ? new(uri.GetLeftPart(UriPartial.Authority), uri.Fragment[1..])
                   : null;
    }

    // The server's tokens: 32 bytes in base64url
    [GeneratedRegex(@"^#[A-Za-z0-9_-]{43}\z")]
    private static partial Regex TokenRegex();
}