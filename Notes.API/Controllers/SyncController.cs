using System.Net.Mime;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Requests.Sync;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Sync;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Services;
using Notes.API.Utils;

namespace Notes.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class SyncController(ISyncService sync, ISyncNotifier notifier, IHostApplicationLifetime lifetime) : ControllerWithUserBase
{
    /// <summary>
    ///     The path of <see cref="Events" />.
    /// </summary>
    public const string EventsPath = "/api/Sync/Events";

    /// <summary>
    ///     How often an open connection repeats itself. Proxies cut one that is silent for long (nginx after a minute), and the page takes a silent one for dead.
    /// </summary>
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromSeconds(25);

    /// <summary>
    ///     Returns the groups and notes changed after <paramref name="since" />, tombstones included. Returns every live one instead (<c>full</c>) when
    ///     <paramref name="since" /> is 0, older than the last tombstone purge, or newer than the server's revision.
    /// </summary>
    /// <param name="since">The cursor of the previous pull, 0 for none.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [HttpGet]
    [ProducesResponseType<SyncPullResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Pull([FromQuery] long since = 0, CancellationToken cancellationToken = default)
    {
        if (since < 0)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "The cursor can't be negative.");

        var response = await sync.Pull(UserId, SessionId, since, cancellationToken);
        return response is null
                   ? Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized)
                   : Ok(response);
    }

    /// <summary>
    ///     Applies group and note changes, each based on the server revision the client last saw. Returns one result per change, in the request's order.
    /// </summary>
    [HttpPost]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<SyncPushResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status413PayloadTooLarge, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Push([FromBody] SyncPushRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Groups.ContainsNull() || request.Notes.ContainsNull() || request.Dashboards.ContainsNull())
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "A change is null.");

        if (request.Groups.Length + request.Notes.Length + request.Dashboards.Length > SyncService.MaxChangesPerPush)
            return Error(StatusCodes.Status413PayloadTooLarge, ErrorCodes.TooManyChanges, $"A push can have at most {SyncService.MaxChangesPerPush} changes.");

        var response = await sync.Push(UserId, SessionId, request, cancellationToken);
        return response is null
                   ? Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized)
                   : Ok(response);
    }

    /// <summary>
    ///     Stays open and tells the page the user's revision (server-sent events): at once, after every change, and every 25 seconds. Ends with the session, and when the
    ///     server stops.
    /// </summary>
    [HttpGet("Events")]
    [DisableHttpMetrics]
    [ProducesResponseType<SyncEventData>(StatusCodes.Status200OK, MediaTypeNames.Text.EventStream)]
    public async Task<IActionResult> Events(CancellationToken cancellationToken = default)
    {
        using var listener = notifier.Listen(UserId);
        if (listener is null)
            return Error(StatusCodes.Status429TooManyRequests, ErrorCodes.RateLimited, "Too many open connections.");

        // An open connection would hold up the stop of the server
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.ApplicationStopping);

        // nginx collects a response before it passes it on, unless told otherwise
        Response.Headers["X-Accel-Buffering"] = "no";

        try
        {
            await TypedResults.ServerSentEvents(GetEvents(listener, stop.Token)).ExecuteAsync(HttpContext);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The page is gone, or the server stops
        }

        return new EmptyResult();
    }

    private async IAsyncEnumerable<SseItem<SyncEventData>> GetEvents(ISyncListener listener, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Listening since before the first read, so no change falls in between
        while (await sync.GetRevision(UserId, SessionId, cancellationToken) is {} revision)
        {
            yield return new(new() { Revision = revision });

            await listener.Wait(RepeatInterval, cancellationToken);
        }
    }
}