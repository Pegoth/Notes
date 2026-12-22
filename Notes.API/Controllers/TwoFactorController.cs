using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Notes.API.Authentication;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Requests.Account;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Account;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;

namespace Notes.API.Controllers;

/// <summary>
///     The current user's two-factor authentication. Turning it on needs a session that was reauthenticated recently and a first valid code;
///     turning it off and replacing the recovery codes need the password and a code.
/// </summary>
[ApiController]
[Route("api/Account/[controller]")]
public class TwoFactorController
(
    NotesDbContext               db,
    ISessionService              sessions,
    PasswordService              passwords,
    TwoFactorService             twoFactor,
    ILogger<TwoFactorController> logger
) : ControllerWithUserBase
{
    // The name the authenticator app lists the account under
    private const string Issuer = "Notes";

    /// <summary>
    ///     Returns whether it is on, and how many recovery codes are left.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<TwoFactorResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        var result = await db.TwoFactors
                             .Where(t => t.UserId == userId)
                             .Select(t => new TwoFactorResponse
                              {
                                  Enabled           = true,
                                  EnabledAt         = t.EnabledAt,
                                  RecoveryCodesLeft = t.RecoveryCodes.Count
                              })
                             .FirstOrDefaultAsync(cancellationToken);

        return Ok(result
               ?? new()
                  {
                      Enabled           = false,
                      RecoveryCodesLeft = 0
                  });
    }

    /// <summary>
    ///     Creates a new key for the authenticator app. Nothing changes until a code of it is sent to <c>POST /api/Account/TwoFactor</c>.
    /// </summary>
    [HttpPost("Setup")]
    [Authorize(Policy = SessionPolicies.Fresh)]
    [ProducesResponseType<TwoFactorSetupResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Setup(CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        if (await twoFactor.IsEnabled(userId, cancellationToken))
            return Changed();

        // The only response that ever holds the key
        Response.Headers.CacheControl = "no-store";

        var key = Base32.Encode(twoFactor.StartSetup(userId, SessionId));
        return Ok(new TwoFactorSetupResponse
        {
            Key = key,
            Uri = Totp.GetUri(Issuer, User.Identity?.Name ?? "", key)
        });
    }

    /// <summary>
    ///     Turns it on with the key of the started setup, and returns the recovery codes.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = SessionPolicies.Fresh)]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Enable([FromBody] TwoFactorEnableRequest request, CancellationToken cancellationToken = default)
    {
        var userId    = UserId;
        var sessionId = SessionId;
        if (await twoFactor.IsEnabled(userId, cancellationToken))
            return Changed();

        var setup = twoFactor.GetSetup(userId, sessionId);
        if (setup is null)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.TwoFactorSetupExpired, "The setup has expired. Start it again.");

        if (CodeError(twoFactor.CheckSetup(userId, setup, request.Code, out var step)) is {} error)
            return error;

        var codes = await twoFactor.Enable(userId, sessionId, setup, step, cancellationToken);
        if (codes is null)
            return Changed();

        var revoked = request.LogOutOtherSessions
                          ? await sessions.Revoke(s => s.UserId == userId && s.Id != sessionId && s.ParentSessionId != sessionId, cancellationToken)
                          : 0;

        logger.LogInformation("User {UserId} turned on two-factor authentication. Revoked {Count} other sessions.", userId, revoked);

        return RecoveryCodes(codes);
    }

    /// <summary>
    ///     Turns it off and forgets the key and the recovery codes.
    /// </summary>
    [HttpPost("Disable")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Disable([FromBody] TwoFactorConfirmRequest request, CancellationToken cancellationToken = default)
    {
        if (await Confirm(request, cancellationToken) is {} error)
            return error;

        var userId = UserId;
        await twoFactor.Disable(userId, cancellationToken);

        logger.LogInformation("User {UserId} turned off two-factor authentication.", userId);

        return NoContent();
    }

    /// <summary>
    ///     Replaces every recovery code with new ones.
    /// </summary>
    [HttpPost("RecoveryCodes")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> ReplaceRecoveryCodes([FromBody] TwoFactorConfirmRequest request, CancellationToken cancellationToken = default)
    {
        if (await Confirm(request, cancellationToken) is {} error)
            return error;

        var userId = UserId;
        var codes  = await twoFactor.ReplaceRecoveryCodes(userId, cancellationToken);
        if (codes is null)
            return Changed();

        logger.LogInformation("User {UserId} replaced their recovery codes.", userId);

        return RecoveryCodes(codes);
    }

    #region Helpers
    /// <summary>
    ///     The error when two-factor authentication is off, or the password or the code is wrong, otherwise null.
    /// </summary>
    private async Task<IActionResult?> Confirm(TwoFactorConfirmRequest request, CancellationToken cancellationToken)
    {
        var userId = UserId;
        var user   = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        if (!await twoFactor.IsEnabled(userId, cancellationToken))
            return Changed();

        var check = await passwords.Check(db,
                                          user,
                                          user.UserName,
                                          request.Password,
                                          true,
                                          cancellationToken);

        if (check.Status is PasswordCheckStatus.LockedOut)
            return LockedOut(check.RetryAfter);

        if (check.Status is not PasswordCheckStatus.Valid)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidPassword, "The password is wrong.");

        // Last, because checking a code uses it up
        return CodeError(await twoFactor.Check(userId, request.Code, true, cancellationToken));
    }

    private OkObjectResult RecoveryCodes(string[] codes)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new RecoveryCodesResponse { RecoveryCodes = codes });
    }

    private ObjectResult Changed()
        => Error(StatusCodes.Status409Conflict, ErrorCodes.TwoFactorChanged, "Two-factor authentication was already turned on or off.");
    #endregion
}