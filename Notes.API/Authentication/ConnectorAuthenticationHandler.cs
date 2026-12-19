using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Notes.API.Interfaces;
using Notes.API.Models.Auth;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Configs;
using Notes.API.Models.Connections;
using Notes.API.Utils;
using OpenIddict.Validation.AspNetCore;

namespace Notes.API.Authentication;

/// <summary>
///     Signs in a connected AI app from <c>Authorization: Bearer &lt;token&gt;</c>. The token is either an access token created in Settings, which is a session token with
///     a prefix, or an OAuth token, which OpenIddict validates and which names its session. Both end in the session, so disconnecting stops both at once.
/// </summary>
public class ConnectorAuthenticationHandler
(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory                               logger,
    UrlEncoder                                   encoder,
    ISessionService                              sessions,
    McpConfig                                    config
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        var token = header[BearerPrefix.Length..].Trim();
        var result = token.StartsWith(ConnectorDefaults.AccessTokenPrefix, StringComparison.Ordinal)
                         ? await sessions.Validate(token[ConnectorDefaults.AccessTokenPrefix.Length..], SessionTokenType.Connector, Context.RequestAborted)
                         : await ValidateOAuthToken();

        return result is null
                   ? AuthenticateResult.Fail("The token is invalid or expired, or the app was disconnected.")
                   : AuthenticateResult.Success(new(new(SessionClaims.CreateIdentity(result.Session, Scheme.Name)), Scheme.Name));
    }

    private async Task<SessionValidationResult?> ValidateOAuthToken()
    {
        var result = await Context.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        return result.Succeeded && result.Principal.GetSessionId() is { } sessionId
                   ? await sessions.ValidateConnection(sessionId, Context.RequestAborted)
                   : null;
    }

    /// <summary>
    ///     Tells the AI app where to sign in (RFC 9728), which is how it finds the OAuth server.
    /// </summary>
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var metadataUrl = new Uri(config.GetPublicUri(), ConnectorDefaults.ResourceMetadataPath + ConnectorDefaults.McpPath).AbsoluteUri;
        var error = string.IsNullOrEmpty(Request.Headers.Authorization.ToString())
                        ? ""
                        : "error=\"invalid_token\", error_description=\"The token is invalid or expired, or the app was disconnected.\", ";

        Response.Headers.WWWAuthenticate = $"Bearer {error}resource_metadata=\"{metadataUrl}\", scope=\"{ConnectorDefaults.Scope}\"";
        await Response.WriteError(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);
    }
}
