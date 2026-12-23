using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Models.Requests.Public;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Public;
using Notes.API.Services;
using Notes.API.Utils;

namespace Notes.API.Controllers;

/// <summary>
///     What anyone may see without a login: the notes of public links.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/[controller]")]
public class PublicController(SharingService sharing) : ControllerBase
{
    /// <summary>
    ///     Returns the note of a public link. Every link that doesn't work gets the same answer, so it says nothing about the others.
    /// </summary>
    [HttpPost("Note")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<PublicNoteResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status429TooManyRequests, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Note([FromBody] PublicNoteRequest request, CancellationToken cancellationToken = default)
    {
        // The note is gone from the visitor's browser when the link is
        Response.Headers.CacheControl = "no-store";

        return await sharing.OpenPublicLink(request.Token, request.UseUp, cancellationToken) is {} note
                   ? Ok(note)
                   : NotFound(new ErrorResponse
                   {
                       Code    = ErrorCodes.ShareEnded,
                       Message = "The link doesn't work."
                   });
    }
}