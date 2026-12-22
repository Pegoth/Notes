using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Notes.API.Controllers.Base;
using Notes.API.Interfaces;
using Notes.API.Models.Requests.Account;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Account;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;

namespace Notes.API.Controllers;

/// <summary>
///     The current user's two-factor authentication. Turning it on needs the password and a first valid code; turning it off and replacing the recovery codes need
///     the password and a code. A recent login isn't enough, because it may have been one with a passkey.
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
) : ControllerWithPasswordBase(db, passwords, twoFactor)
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
        var result = await DB.TwoFactors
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
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<TwoFactorSetupResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Setup([FromBody] TwoFactorSetupRequest request, CancellationToken cancellationToken = default)
    {
        if (await GetUser(cancellationToken) is not {} user)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        if (await TwoFactor.IsEnabled(user.Id, cancellationToken))
            return TwoFactorChanged();

        if (await CheckPassword(user, request.Password, cancellationToken) is {} error)
            return error;

        // The only response that ever holds the key
        Response.Headers.CacheControl = "no-store";

        var key = Base32.Encode(TwoFactor.StartSetup(user.Id, SessionId));
        return Ok(new TwoFactorSetupResponse
        {
            Key = key,
            Uri = Totp.GetUri(Issuer, user.UserName, key)
        });
    }

    /// <summary>
    ///     Turns it on with the key of the setup that this session started with the password, and returns the recovery codes.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Enable([FromBody] TwoFactorEnableRequest request, CancellationToken cancellationToken = default)
    {
        var userId    = UserId;
        var sessionId = SessionId;
        if (await TwoFactor.IsEnabled(userId, cancellationToken))
            return TwoFactorChanged();

        var setup = TwoFactor.GetSetup(userId, sessionId);
        if (setup is null)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.TwoFactorSetupExpired, "The setup has expired. Start it again.");

        if (CodeError(TwoFactor.CheckSetup(userId, setup, request.Code, out var step)) is {} error)
            return error;

        var codes = await TwoFactor.Enable(userId, sessionId, setup, step, cancellationToken);
        if (codes is null)
            return TwoFactorChanged();

        var revoked = request.LogOutOtherSessions
                          ? await sessions.RevokeAll(userId, sessionId, cancellationToken)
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
        await TwoFactor.Disable(userId, cancellationToken);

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
        var codes  = await TwoFactor.ReplaceRecoveryCodes(userId, cancellationToken);
        if (codes is null)
            return TwoFactorChanged();

        logger.LogInformation("User {UserId} replaced their recovery codes.", userId);

        return RecoveryCodes(codes);
    }

    #region Helpers
    /// <summary>
    ///     The error when two-factor authentication is off, or the password or the code is wrong, otherwise null.
    /// </summary>
    private async Task<IActionResult?> Confirm(TwoFactorConfirmRequest request, CancellationToken cancellationToken)
    {
        if (await GetUser(cancellationToken) is not {} user)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        return await TwoFactor.IsEnabled(user.Id, cancellationToken)
                   ? await Confirm(user, request.Password, request.Code, cancellationToken)
                   : TwoFactorChanged();
    }

    private OkObjectResult RecoveryCodes(string[] codes)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(new RecoveryCodesResponse { RecoveryCodes = codes });
    }
    #endregion
}