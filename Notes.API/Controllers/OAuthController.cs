using System.Globalization;
using System.Net.Mime;
using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Authentication;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Connections;
using Notes.API.Services;
using Notes.API.Utils;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Notes.API.Controllers;

/// <summary>
///     The OAuth server for AI apps. OpenIddict has already checked a request when it gets here, and answers the other endpoints itself (keys, discovery, revocation).
/// </summary>
[ApiController]
[McpOnly]
[ApiExplorerSettings(IgnoreApi = true)]
[Route("api/[controller]")]
public class OAuthController
(
    ConnectionService               connections,
    ISessionService                 sessions,
    IOpenIddictApplicationManager   applications,
    IOpenIddictAuthorizationManager authorizations,
    McpConfig                       config,
    ILogger<OAuthController>        logger
) : ControllerBase
{
    private const string TicketParameter = "ticket";
    private const string DeniedParameter = "denied";

    /// <summary>
    ///     Where an AI app sends the browser. The first time it goes on to the consent page with the same query: the session cookie is SameSite=Strict, so it isn't sent
    ///     with a request that started on another site. The page comes back here with a ticket, or with <c>denied=true</c>.
    /// </summary>
    [HttpGet("Authorize")]
    public async Task<IActionResult> Authorize(CancellationToken cancellationToken = default)
    {
        // Errors that weren't sent to the app, because it isn't known, its address isn't, or the request was refused before those were checked
        if (HttpContext.GetOpenIddictServerResponse() is { Error: not null } response)
            return ShowError(response.ErrorDescription);

        // OpenIddict takes the registered address when there is only one, but the user approves what the request says
        var request = HttpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OAuth request is missing.");
        if (string.IsNullOrEmpty(request.RedirectUri))
            return ShowError("The redirect_uri parameter is missing.");

        if (Request.Query[DeniedParameter] == "true")
            return Refuse(Errors.AccessDenied, "The user denied the request.");

        var query = new QueryBuilder(Request.Query.Where(p => p.Key is not TicketParameter and not DeniedParameter)
                                            .SelectMany(p => p.Value, (p, value) => KeyValuePair.Create(p.Key, value ?? "")));

        var ticketId = Request.Query[TicketParameter].ToString();
        if (string.IsNullOrEmpty(ticketId))
            return RedirectToConsent(query);

        var session = (await HttpContext.AuthenticateAsync(SessionSchemes.Session)).Principal;
        if (session?.GetUserId() is not {} userId
         || session.GetSessionId() is not {} sessionId
         || connections.TakeTicket(ticketId,
                                   userId,
                                   sessionId,
                                   request.ClientId,
                                   request.RedirectUri,
                                   request.CodeChallenge) is not {} ticket)
            return AskAgain();

        var application = await applications.FindByClientIdAsync(ticket.ClientId, cancellationToken) ?? throw new InvalidOperationException("The OAuth application is missing.");
        var identity    = new ClaimsIdentity(nameof(OAuthController), Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, userId.ToString(CultureInfo.InvariantCulture))
                .SetScopes(ConnectorDefaults.Scope, Scopes.OfflineAccess)
                .SetResources(config.GetMcpUrl());

        var authorization = await authorizations.CreateAsync(identity,
                                                             identity.GetClaim(Claims.Subject)!,
                                                             (await applications.GetIdAsync(application, cancellationToken))!,
                                                             AuthorizationTypes.AdHoc,
                                                             identity.GetScopes(),
                                                             cancellationToken);

        var authorizationId = (await authorizations.GetIdAsync(authorization, cancellationToken))!;
        if (await connections.Connect(ticket, authorizationId, cancellationToken) is not {} connectionId)
            return AskAgain();

        logger.LogInformation("User {UserId} connected the AI app {ClientId} as connection {ConnectionId}.", userId, ticket.ClientId, connectionId);

        identity.SetClaim(SessionClaims.SessionId, connectionId.ToString(CultureInfo.InvariantCulture))
                .SetAuthorizationId(authorizationId)
                .SetDestinations(_ => [Destinations.AccessToken]);

        return SignIn(new(identity), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        // Too late, another login in between, or logged out just now
        RedirectResult AskAgain()
        {
            query.Add("expired", "true");
            return RedirectToConsent(query);
        }
    }

    /// <summary>
    ///     Trades a code or a refresh token for new tokens, as long as the connection exists.
    /// </summary>
    [HttpPost("Token")]
    public async Task<IActionResult> Token(CancellationToken cancellationToken = default)
    {
        var principal = (await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal;
        if (principal?.GetSessionId() is not {} sessionId || await sessions.ValidateConnection(sessionId, cancellationToken) is null)
            return Refuse(Errors.InvalidGrant, "The app was disconnected.");

        return SignIn(principal, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>
    ///     Names this server as the OAuth server of the MCP endpoint (RFC 9728). The address with the endpoint's path is the right one, some apps only try the other.
    /// </summary>
    [HttpGet(ConnectorDefaults.ResourceMetadataPath)]
    [HttpGet(ConnectorDefaults.ResourceMetadataPath + ConnectorDefaults.McpPath)]
    [Produces(MediaTypeNames.Application.Json)]
    public IActionResult ResourceMetadata()
        => Ok(new Dictionary<string, object>
        {
            ["resource"]                 = config.GetMcpUrl(),
            ["resource_name"]            = "Notes",
            ["authorization_servers"]    = new[] { config.GetPublicUri().AbsoluteUri },
            ["scopes_supported"]         = new[] { ConnectorDefaults.Scope, Scopes.OfflineAccess },
            ["bearer_methods_supported"] = new[] { "header" }
        });

    /// <summary>
    ///     Shows that the request can't be answered. The reason goes to the log only: the page must not show text from a link.
    /// </summary>
    private RedirectResult ShowError(string? description)
    {
        var known = config.GetClients().Any(c => c.Id == Request.Query[Parameters.ClientId].ToString());
        logger.LogWarning("Refused an OAuth request: {Description}", description);

        return RedirectToConsent(new()
        {
            {
                "error", known
                             ? "request"
                             : "client"
            }
        });
    }

    private RedirectResult RedirectToConsent(QueryBuilder query)
        => Redirect(ConnectorDefaults.ConsentPath + query.ToQueryString());

    private ForbidResult Refuse(string error, string description)
        => Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                  {
                      [OpenIddictServerAspNetCoreConstants.Properties.Error]            = error,
                      [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description
                  }),
                  OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
}