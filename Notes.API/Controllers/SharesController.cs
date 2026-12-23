using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Notes.API.Controllers.Base;
using Notes.API.Models.Requests.Shares;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Shares;
using Notes.API.Models.Responses.Shares.Sub;
using Notes.API.Services;
using Notes.API.Utils;

namespace Notes.API.Controllers;

/// <summary>
///     Sharing the current user's notes with others, and answering their invitations, which come as notices of the sync pull.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class SharesController(SharingService sharing, TimeProvider time) : ControllerWithUserBase
{
    /// <summary>
    ///     Lists everything that the user shares, and whom they ignore.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<SharesResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> List(CancellationToken cancellationToken = default)
        => Ok(await sharing.Get(UserId, cancellationToken));

    #region Owner
    /// <summary>
    ///     Invites a user to a note by their name. A name that nobody has gets the same answer as any other.
    /// </summary>
    [HttpPost("People")]
    [EnableRateLimiting(RateLimitPolicies.Sharing)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ShareData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Invite([FromBody] ShareCreateRequest request, CancellationToken cancellationToken = default)
    {
        if (IsOver(request.ExpiresAt))
            return OverError();

        var (share, code) = await sharing.Invite(UserId, SessionId, request, cancellationToken);
        return code is null
                   ? Ok(share)
                   : ShareError(code);
    }

    /// <summary>
    ///     Changes what someone may do with a note, and the end of an open invitation.
    /// </summary>
    [HttpPut("People/{id}")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ShareData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Update(uint id, [FromBody] ShareUpdateRequest request, CancellationToken cancellationToken = default)
    {
        if (IsOver(request.ExpiresAt))
            return OverError();

        var (share, code) = await sharing.Update(UserId, SessionId, id, request, cancellationToken);
        return code is null
                   ? Ok(share)
                   : ShareError(code);
    }

    /// <summary>
    ///     Stops sharing a note with someone, or withdraws the invitation. They keep the note until they adopt or delete it.
    /// </summary>
    [HttpDelete("People/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Stop(uint id, CancellationToken cancellationToken = default)
        => NoContentOrError(await sharing.Stop(UserId, SessionId, id, cancellationToken));

    /// <summary>
    ///     Makes a link to a note, for users of the server or for anyone.
    /// </summary>
    [HttpPost("Links")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ShareLinkData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> CreateLink([FromBody] ShareLinkCreateRequest request, CancellationToken cancellationToken = default)
    {
        if (IsOver(request.ExpiresAt))
            return OverError();

        var (link, code) = await sharing.CreateLink(UserId, SessionId, request, cancellationToken);
        return code is null
                   ? Ok(link)
                   : ShareError(code);
    }

    /// <summary>
    ///     Changes what a link lets people do and until when it works. Those who accepted it already keep what they have.
    /// </summary>
    [HttpPut("Links/{id}")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ShareLinkData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> UpdateLink(uint id, [FromBody] ShareUpdateRequest request, CancellationToken cancellationToken = default)
    {
        if (IsOver(request.ExpiresAt))
            return OverError();

        var (link, code) = await sharing.UpdateLink(UserId, SessionId, id, request, cancellationToken);
        return code is null
                   ? Ok(link)
                   : ShareError(code);
    }

    /// <summary>
    ///     Revokes a link. Those who accepted it already keep the note.
    /// </summary>
    [HttpDelete("Links/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> RevokeLink(uint id, CancellationToken cancellationToken = default)
        => NoContentOrError(await sharing.RevokeLink(UserId, SessionId, id, cancellationToken));
    #endregion

    #region Recipient
    /// <summary>
    ///     Says what a link for users of the server offers.
    /// </summary>
    [HttpPost("Link")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ShareLinkOfferResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> GetLink([FromBody] ShareLinkRequest request, CancellationToken cancellationToken = default)
        => await sharing.GetLinkOffer(UserId, request.Token, cancellationToken) is {} offer
               ? Ok(offer)
               : ShareError(ErrorCodes.ShareEnded);

    /// <summary>
    ///     Accepts the note of a link. It comes with the next sync. Someone who has it already gets that one, and the link isn't used up.
    /// </summary>
    [HttpPost("Link/Accept")]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ShareAcceptResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> AcceptLink([FromBody] ShareLinkRequest request, CancellationToken cancellationToken = default)
    {
        var (response, code) = await sharing.AcceptLink(UserId, SessionId, request.Token, cancellationToken);
        return code is null
                   ? Ok(response)
                   : ShareError(code);
    }

    /// <summary>
    ///     Accepts an invitation. The note comes with the next sync.
    /// </summary>
    [HttpPost("Invitations/{id}/Accept")]
    [ProducesResponseType<ShareAcceptResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Accept(uint id, CancellationToken cancellationToken = default)
    {
        var (response, code) = await sharing.Accept(UserId, SessionId, id, cancellationToken);
        return code is null
                   ? Ok(response)
                   : ShareError(code);
    }

    /// <summary>
    ///     Declines an invitation.
    /// </summary>
    [HttpPost("Invitations/{id}/Decline")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Decline(uint id, CancellationToken cancellationToken = default)
        => NoContentOrError(await sharing.Decline(UserId, SessionId, id, cancellationToken));

    /// <summary>
    ///     Ignores the user who sent an invitation: no more of theirs arrive, and they aren't told.
    /// </summary>
    [HttpPost("Invitations/{id}/Ignore")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Ignore(uint id, CancellationToken cancellationToken = default)
        => NoContentOrError(await sharing.Ignore(UserId, SessionId, id, cancellationToken));

    /// <summary>
    ///     Gets invitations from an ignored user again.
    /// </summary>
    [HttpDelete("Ignored/{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> StopIgnoring(uint id, CancellationToken cancellationToken = default)
        => NoContentOrError(await sharing.StopIgnoring(UserId, id, cancellationToken)
                                ? null
                                : ErrorCodes.NotFound);

    /// <summary>
    ///     Makes a received note that is no longer shared the user's own.
    /// </summary>
    [HttpPost("Received/{noteId}/Adopt")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Adopt(Guid noteId, CancellationToken cancellationToken = default)
        => NoContentOrError(await sharing.Adopt(UserId, SessionId, noteId, cancellationToken));
    #endregion

    #region Helpers
    private bool IsOver(DateTime? expiresAt)
        => expiresAt is {} end && end.ToUniversalTime() <= time.GetUtcNow().UtcDateTime;

    private ObjectResult OverError()
        => Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "The end must be in the future.");

    private IActionResult NoContentOrError(string? code)
        => code is null
               ? NoContent()
               : ShareError(code);

    private ObjectResult ShareError(string code)
        => code switch
        {
            ErrorCodes.Unauthorized          => Error(StatusCodes.Status401Unauthorized, code),
            ErrorCodes.Forbidden             => Error(StatusCodes.Status403Forbidden, code, "A received note can't be shared, and can be adopted only when it is no longer shared."),
            ErrorCodes.NotFound              => Error(StatusCodes.Status404NotFound, code, "It doesn't exist."),
            ErrorCodes.ShareEnded            => Error(StatusCodes.Status404NotFound, code, "The invitation, the link or the sharing has ended."),
            ErrorCodes.ShareWithSelf         => Error(StatusCodes.Status400BadRequest, code, "A note can't be shared with oneself."),
            ErrorCodes.AlreadyShared         => Error(StatusCodes.Status409Conflict, code, "The note is already shared with this name."),
            ErrorCodes.TooManyShares         => Error(StatusCodes.Status409Conflict, code, "The note is shared with as many people as the server allows."),
            ErrorCodes.TooManyLinks          => Error(StatusCodes.Status409Conflict, code, "The note has as many links as the server allows."),
            ErrorCodes.PublicSharingDisabled => Error(StatusCodes.Status403Forbidden, code, "The server has public links turned off."),
            _                                => throw new InvalidOperationException($"Unknown error code {code}.")
        };
    #endregion
}