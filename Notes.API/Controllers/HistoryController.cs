using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.History;
using Notes.API.Utils;

namespace Notes.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HistoryController(IHistoryService history) : ControllerWithUserBase
{
    /// <summary>
    ///     Returns what was written to the versions after <paramref name="since" />, one page at a time (pull again with the cursor while <c>more</c> is true).
    ///     Returns the newest page of the whole history instead (<c>full</c>) when <paramref name="since" /> is 0 or newer than the server's revision. Then pull the
    ///     older ones with <paramref name="before" /> while <c>more</c> is true.
    /// </summary>
    /// <param name="since">The cursor of the previous pull, 0 for none.</param>
    /// <param name="before">The lowest version id of the previous page, to get the versions older than that. Replaces <paramref name="since" />.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [HttpGet]
    [ProducesResponseType<HistoryPullResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Pull([FromQuery] long since = 0, [FromQuery] long? before = null, CancellationToken cancellationToken = default)
    {
        if (since < 0)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "The cursor can't be negative.");

        var response = before is null
                           ? await history.Pull(UserId, since, cancellationToken)
                           : await history.PullOlder(UserId, before.Value, cancellationToken);

        return response is null
                   ? Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized)
                   : Ok(response);
    }
}