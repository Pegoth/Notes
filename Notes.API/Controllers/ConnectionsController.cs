using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Authentication;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Requests.Connections;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Connections;
using Notes.API.Models.Responses.Connections.Sub;
using Notes.API.Services;
using Notes.API.Utils;

namespace Notes.API.Controllers;

/// <summary>
///     The current user's connected AI apps. Giving access needs a session that was reauthenticated recently, otherwise 403 <c>ReauthenticationRequired</c>;
///     looking and disconnecting don't. Everything but the list answers 404 while <c>Mcp:Enabled</c> is off.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class ConnectionsController
(
    ConnectionService              connections,
    ISessionService                sessions,
    McpConfig                      config,
    ILogger<ConnectionsController> logger
) : ControllerWithUserBase
{
    /// <summary>
    ///     Lists the connections, with what is needed to add more.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<ConnectionsResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> List(CancellationToken cancellationToken = default)
    {
        if (config.Enabled is not true)
            return Ok(new ConnectionsResponse
            {
                Enabled     = false,
                Clients     = [],
                Groups      = [],
                Connections = []
            });

        return Ok(new ConnectionsResponse
        {
            Enabled = true,
            McpUrl  = config.GetMcpUrl(),
            Clients = config.GetClients()
                            .Select(c => new ConnectionClientData
                             {
                                 Id   = c.Id,
                                 Name = c.Name
                             })
                            .ToArray(),
            Groups      = await connections.GetGroups(UserId, cancellationToken),
            Connections = await connections.GetConnections(UserId, null, cancellationToken)
        });
    }

    /// <summary>
    ///     What the consent page shows for an AI app.
    /// </summary>
    [HttpGet("Request")]
    [McpOnly]
    [Authorize(Policy = SessionPolicies.Fresh)]
    [ProducesResponseType<ConnectionRequestResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> GetRequest([FromQuery] string clientId, CancellationToken cancellationToken = default)
    {
        var client = config.GetClients().FirstOrDefault(c => c.Id == clientId);
        if (client is null)
            return Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The app isn't known to this server.");

        return Ok(new ConnectionRequestResponse
        {
            Client = new()
            {
                Id   = client.Id,
                Name = client.Name
            },
            Groups      = await connections.GetGroups(UserId, cancellationToken),
            Connections = await connections.GetConnections(UserId, client.Id, cancellationToken)
        });
    }

    /// <summary>
    ///     Approves an AI app's request. The ticket goes back to the authorization endpoint, with the same request, in this browser.
    /// </summary>
    [HttpPost("Approve")]
    [McpOnly]
    [Authorize(Policy = SessionPolicies.Fresh)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ConnectionApproveResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public IActionResult Approve([FromBody] ConnectionApproveRequest request)
        => config.GetClients().Any(c => c.Id == request.ClientId)
               ? Ok(new ConnectionApproveResponse { Ticket = connections.CreateTicket(UserId, SessionId, request) })
               : Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The app isn't known to this server.");

    /// <summary>
    ///     Creates an access token, for AI apps and scripts that can't sign in with OAuth.
    /// </summary>
    [HttpPost("Token")]
    [McpOnly]
    [Authorize(Policy = SessionPolicies.Fresh)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<AccessTokenCreateResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> CreateToken([FromBody] AccessTokenCreateRequest request, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        if (await connections.CreateAccessToken(userId, SessionId, request.Name, request.Permissions, cancellationToken) is not var (id, token))
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        logger.LogInformation("User {UserId} created the access token of connection {ConnectionId}.", userId, id);

        return Ok(new AccessTokenCreateResponse
        {
            Connection = await connections.GetConnection(userId, id, cancellationToken) ?? throw new InvalidOperationException("The new connection is missing."),
            Token      = token
        });
    }

    /// <summary>
    ///     Renames a connection and replaces its permissions, which apply at once.
    /// </summary>
    [HttpPut("{id}")]
    [McpOnly]
    [Authorize(Policy = SessionPolicies.Fresh)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ConnectionData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Update(uint id, [FromBody] ConnectionUpdateRequest request, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        if (!await connections.Update(userId, id, request.Name, request.Permissions, cancellationToken) || await connections.GetConnection(userId, id, cancellationToken) is not {} connection)
            return ConnectionNotFound();

        logger.LogInformation("User {UserId} changed connection {ConnectionId}.", userId, id);

        return Ok(connection);
    }

    /// <summary>
    ///     Disconnects an AI app. Its tokens stop working at once.
    /// </summary>
    [HttpDelete("{id}")]
    [McpOnly]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Disconnect(uint id, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        if (await sessions.Revoke(s => s.Id == id && s.UserId == userId && s.Connection != null, cancellationToken) == 0)
            return ConnectionNotFound();

        logger.LogInformation("User {UserId} disconnected connection {ConnectionId}.", userId, id);

        return NoContent();
    }

    private ObjectResult ConnectionNotFound()
        => Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The connection doesn't exist.");
}