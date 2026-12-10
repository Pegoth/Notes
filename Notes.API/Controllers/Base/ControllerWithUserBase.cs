using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Models.Responses;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Controllers.Base;

/// <summary>
///     Requires a web or app session (the default policy) and exposes the session's claims.
/// </summary>
[Authorize]
[ProducesResponseType<ErrorResponse>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.Json)]
[ProducesResponseType<ErrorResponse>(StatusCodes.Status429TooManyRequests, MediaTypeNames.Application.Json)]
public abstract class ControllerWithUserBase : ControllerBase
{
    protected uint UserId => User.GetUserId() ?? throw new InvalidOperationException("The request has no authenticated user.");

    protected uint SessionId => User.GetSessionId() ?? throw new InvalidOperationException("The request has no authenticated session.");

    protected SessionKind SessionKind => User.GetSessionKind() ?? throw new InvalidOperationException("The request has no authenticated session.");

    /// <summary>
    ///     An <see cref="ErrorResponse" /> with the given status code.
    /// </summary>
    protected ObjectResult Error(int statusCode, string code, string? message = null)
        => StatusCode(statusCode,
                      new ErrorResponse
                      {
                          Code    = code,
                          Message = message
                      });

    /// <summary>
    ///     429 <c>TooManyFailedLogins</c> with Retry-After.
    /// </summary>
    protected ObjectResult LockedOut(TimeSpan retryAfter)
    {
        Response.SetRetryAfter(retryAfter);
        return Error(StatusCodes.Status429TooManyRequests, ErrorCodes.TooManyFailedLogins, "Too many failed password attempts. Try again later.");
    }
}