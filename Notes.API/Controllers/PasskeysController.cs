using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Notes.API.Controllers.Base;
using Notes.API.Models.Configs;
using Notes.API.Models.Requests.Account;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Account.Sub;
using Notes.API.Models.Responses.Auth;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;

namespace Notes.API.Controllers;

/// <summary>
///     The current user's passkeys. Adding one needs the password, and a code while two-factor authentication is on; logging in with one is in
///     <see cref="AuthController" />.
/// </summary>
[ApiController]
[Route("api/Account/[controller]")]
public class PasskeysController
(
    NotesDbContext              db,
    PasswordService             passwords,
    TwoFactorService            twoFactor,
    PasskeyService              passkeys,
    PasskeysConfig              config,
    ILogger<PasskeysController> logger
) : ControllerWithPasswordBase(db, passwords, twoFactor)
{
    /// <summary>
    ///     Lists the passkeys, and tells whether a login with one also needs a two-factor code. Answers also while the server has passkeys turned off.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PasskeysResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken = default)
    {
        if (!config.Enabled)
            return Ok(new PasskeysResponse
            {
                Enabled  = false,
                Passkeys = []
            });

        var userId = UserId;
        return Ok(new PasskeysResponse
        {
            Enabled     = true,
            AsksForCode = await TwoFactor.AsksAfterPasskey(userId, cancellationToken),
            Passkeys = await DB.Passkeys
                               .Where(p => p.UserId == userId)
                               .OrderBy(p => p.Id)
                               .Select(p => new PasskeyData
                                {
                                    Id         = p.Id,
                                    Name       = p.Name,
                                    CreatedAt  = p.CreatedAt,
                                    LastUsedAt = p.LastUsedAt
                                })
                               .ToArrayAsync(cancellationToken)
        });
    }

    /// <summary>
    ///     Starts adding a passkey: returns what the browser makes it from.
    /// </summary>
    [HttpPost("Options")]
    [PasskeysOnly]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<PasskeyOptionsResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Options([FromBody] PasskeyOptionsRequest request, CancellationToken cancellationToken = default)
    {
        if (await GetUser(cancellationToken) is not {} user)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        if (await Confirm(user, request.Password, request.Code, cancellationToken) is {} error)
            return error;

        return Ok(await passkeys.StartAdding(user, SessionId, HttpContext));
    }

    /// <summary>
    ///     Stores the passkey that the browser made. The user's other devices show a notice about it.
    /// </summary>
    [HttpPost]
    [PasskeysOnly]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<PasskeyData>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Add([FromBody] PasskeyAddRequest request, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        var (passkey, errorCode) = await passkeys.Add(userId, SessionId, request, HttpContext, cancellationToken);
        if (passkey is null)
            return PasskeyError(errorCode);

        logger.LogInformation("User {UserId} added passkey {PasskeyId}.", userId, passkey.Id);

        return Ok(new PasskeyData
        {
            Id        = passkey.Id,
            Name      = passkey.Name,
            CreatedAt = passkey.CreatedAt
        });
    }

    /// <summary>
    ///     Deletes a passkey, so it can't log in any more. The device or password manager keeps its half, which is of no use then.
    /// </summary>
    [HttpDelete("{id}")]
    [PasskeysOnly]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Delete(uint id, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        if (await DB.Passkeys.Where(p => p.Id == id && p.UserId == userId).ExecuteDeleteAsync(cancellationToken) == 0)
            return Error(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The passkey doesn't exist.");

        logger.LogInformation("User {UserId} deleted passkey {PasskeyId}.", userId, id);

        return NoContent();
    }

    /// <summary>
    ///     Sets whether a login with a passkey also needs a two-factor code. Only while two-factor authentication is on.
    /// </summary>
    [HttpPut("AskForCode")]
    [PasskeysOnly]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> AskForCode([FromBody] PasskeyAskForCodeRequest request, CancellationToken cancellationToken = default)
    {
        if (await GetUser(cancellationToken) is not {} user)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        if (!await TwoFactor.IsEnabled(user.Id, cancellationToken))
            return TwoFactorChanged();

        if (await Confirm(user, request.Password, request.Code, cancellationToken) is {} error)
            return error;

        if (!await TwoFactor.SetAskAfterPasskey(user.Id, request.AskForCode, cancellationToken))
            return TwoFactorChanged();

        logger.LogInformation("User {UserId} set the two-factor code after a passkey to {AskForCode}.", user.Id, request.AskForCode);

        return NoContent();
    }
}