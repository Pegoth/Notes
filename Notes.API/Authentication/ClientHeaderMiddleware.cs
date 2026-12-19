using System.Globalization;
using Notes.API.Models.Connections;
using Notes.API.Utils;

namespace Notes.API.Authentication;

/// <summary>
///     CSRF protection and client version check for <c>/api</c>. Every request except GET and HEAD must send <c>X-Notes-Client: &lt;protocolVersion&gt;</c>,
///     which a cross-site form can't. A version below <see cref="ClientProtocol.Minimum" /> gets 426. Device-token requests are exempt,
///     and so are the OAuth endpoints that AI apps call themselves, which use no cookie.
/// </summary>
public class ClientHeaderMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (!request.Path.StartsWithSegments("/api")
         || SessionAuthenticationHandler.GetDeviceToken(request) is not null
         || request.Path.Equals(ConnectorDefaults.TokenPath, StringComparison.OrdinalIgnoreCase)
         || request.Path.Equals(ConnectorDefaults.RevocationPath, StringComparison.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

        var header = request.Headers[ClientProtocol.HeaderName].ToString();
        if (string.IsNullOrEmpty(header))
        {
            if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
                await next(context);
            else
                await context.Response.WriteError(StatusCodes.Status400BadRequest, ErrorCodes.MissingClientHeader, $"The {ClientProtocol.HeaderName} header is required.");

            return;
        }

        if (!int.TryParse(header, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            await context.Response.WriteError(StatusCodes.Status400BadRequest, ErrorCodes.MissingClientHeader, $"The {ClientProtocol.HeaderName} header must be a protocol version number.");
            return;
        }

        if (version < ClientProtocol.Minimum)
        {
            await context.Response.WriteError(StatusCodes.Status426UpgradeRequired, ErrorCodes.ClientOutdated, $"Protocol version {version} is no longer supported. The minimum is {ClientProtocol.Minimum}.");
            return;
        }

        await next(context);
    }
}