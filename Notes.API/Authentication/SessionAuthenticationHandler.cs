using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Services;

namespace Notes.API.Authentication;

/// <summary>
///     Resolves the session token through <see cref="ISessionService" />. Registered twice: <see cref="SessionSchemes.Session" /> reads the cookie,
///     <see cref="SessionSchemes.Device" /> reads <c>Authorization: Device &lt;token&gt;</c>.
/// </summary>
public class SessionAuthenticationHandler
(
    IOptionsMonitor<SessionAuthenticationOptions> options,
    ILoggerFactory                                logger,
    UrlEncoder                                    encoder,
    ISessionService                               sessions,
    KnownDeviceService                            devices
) : AuthenticationHandler<SessionAuthenticationOptions>(options, logger, encoder)
{
    public const string DeviceAuthorizationPrefix = "Device ";

    /// <summary>
    ///     Set in <see cref="HttpContext.Items" /> when the request had a session cookie that no longer maps to a session, so the 401 response can clear it.
    /// </summary>
    public const string InvalidCookieItem = "Notes.InvalidSessionCookie";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Options.IsDevice
                        ? GetDeviceToken(Request)
                        : Request.Cookies[sessions.CookieName];

        if (string.IsNullOrEmpty(token))
            return AuthenticateResult.NoResult();

        var result = await sessions.Validate(token,
                                             Options.IsDevice
                                                 ? SessionTokenType.Device
                                                 : SessionTokenType.Cookie,
                                             Context.RequestAborted);

        if (result is null)
        {
            if (!Options.IsDevice)
                Context.Items[InvalidCookieItem] = true;

            return AuthenticateResult.Fail("The session is invalid or expired.");
        }

        var session = result.Session;

        // The expiry slid, so the cookie's Max-Age must follow
        if (result.Renewed && !Options.IsDevice)
        {
            sessions.AppendCookie(Response, token, session.ExpiresAt);

            // Also for the devices that signed in before there was such a cookie
            devices.Remember(Response, session.UserId);
        }

        return AuthenticateResult.Success(new(new(SessionClaims.CreateIdentity(session, Scheme.Name)), Scheme.Name));
    }

    /// <summary>
    ///     The token from <c>Authorization: Device &lt;token&gt;</c>, or null.
    /// </summary>
    public static string? GetDeviceToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.ToString();
        return header.StartsWith(DeviceAuthorizationPrefix, StringComparison.OrdinalIgnoreCase)
                   ? header[DeviceAuthorizationPrefix.Length..].Trim()
                   : null;
    }
}