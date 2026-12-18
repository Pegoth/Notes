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
    ///     Returns the note versions written after <paramref name="since" />, one page at a time (pull again with the cursor while <c>more</c> is true).
    ///     Returns all of them instead (<c>full</c>) when <paramref name="since" /> is 0 or newer than the server's revision.
    /// </summary>
    /// <param name="since">The cursor of the previous pull, 0 for none.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    [HttpGet]
    [ProducesResponseType<HistoryPullResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Pull([FromQuery] long since = 0, CancellationToken cancellationToken = default)
    {
        if (since < 0)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "The cursor can't be negative.");

        var response = await history.Pull(UserId, since, cancellationToken);
        return response is null
                   ? Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized)
                   : Ok(response);
    }
}
