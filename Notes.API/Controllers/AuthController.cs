using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Notes.API.Authentication;
using Notes.API.Controllers.Base;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Requests.Auth;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Auth;
using Notes.API.Services;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController
(
    NotesDbContext          db,
    ISessionService         sessions,
    PasswordService         passwords,
    TwoFactorService        twoFactor,
    KnownDeviceService      devices,
    ILogger<AuthController> logger
) : ControllerWithUserBase
{
    /// <summary>
    ///     Checks the credentials, creates a web or app session and sets the session cookie.
    ///     A user with two-factor authentication also needs a code: the right password without one is answered with 403 <c>TwoFactorRequired</c>.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("Login")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken = default)
    {
        using var activity = Telemetry.StartActivity("auth.login");

        if (request.Kind is not (SessionKind.Web or SessionKind.App))
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "Kind must be Web or App.");

        var normalizedUserName = UserDbo.Normalize(request.UserName);
        var user               = await db.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken);

        // Logged instead of the name as typed, which can hold line breaks, or a password typed into the wrong field
        var ipAddress = HttpContext.GetClientIpAddress();

        // Strangers' failed logins don't lock out the devices that the user has logged in on
        var deviceKnownSince = user is null
                                   ? null
                                   : devices.GetKnownSince(Request, user.Id);

        var isKnownDevice = deviceKnownSince is not null;

        var check = await passwords.Check(db,
                                          user,
                                          request.UserName,
                                          request.Password,
                                          isKnownDevice,
                                          cancellationToken);

        if (check.Status is PasswordCheckStatus.LockedOut)
        {
            if (user is null)
                logger.LogWarning("Login refused for an unknown user name from {IpAddress}, too many failures.", ipAddress);
            else
                logger.LogWarning("Login refused for user {UserId} from {IpAddress}, too many failures.", user.Id, ipAddress);

            return LockedOut(check.RetryAfter);
        }

        if (check.Status is not PasswordCheckStatus.Valid || user is null)
        {
            if (user is null)
                logger.LogInformation("Failed login for an unknown user name from {IpAddress}.", ipAddress);
            else
                logger.LogInformation("Failed login for user {UserId} from {IpAddress}.", user.Id, ipAddress);

            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.InvalidCredentials, "The user name or password is wrong.");
        }

        // Only after the right password, so nobody else learns that the user has it on
        if (await twoFactor.IsEnabled(user.Id, cancellationToken) && await CheckCode(user.Id, request.Code, isKnownDevice, cancellationToken) is {} codeError)
            return codeError;

        var session = await sessions.CreateLogin(user.Id,
                                                 request.Kind,
                                                 request.DeviceName,
                                                 Request.Headers.UserAgent.ToString(),
                                                 ipAddress,
                                                 deviceKnownSince,
                                                 cancellationToken);

        sessions.AppendCookie(Response, session.Token, session.ExpiresAt);
        devices.Remember(Response, user.Id, session.DeviceKnownSince);

        logger.LogInformation("User {UserId} logged in with a {SessionKind} session {SessionId}.", user.Id, request.Kind, session.SessionId);

        return Ok(new MeResponse
        {
            UserId      = user.Id,
            UserName    = user.UserName,
            IsAdmin     = user.IsAdmin,
            SessionId   = session.SessionId,
            SessionKind = request.Kind,
            FreshUntil  = sessions.GetFreshUntil(session.ReauthenticatedAt)
        });
    }

    /// <summary>
    ///     Revokes the current session and its child sessions (the app's widget session), and clears the cookie.
    /// </summary>
    [HttpPost("Logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken = default)
    {
        var sessionId = SessionId;
        await sessions.Revoke(s => s.Id == sessionId, cancellationToken);
        sessions.DeleteCookie(Response);

        logger.LogInformation("User {UserId} logged out of session {SessionId}.", UserId, sessionId);

        return NoContent();
    }

    /// <summary>
    ///     A device that got a 401 <c>DeviceErased</c> confirms that it deleted its notes, with its cookie or its widget's token. Ends its session, and tells the user's
    ///     other devices. The answer is the same when there was nothing to confirm.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("Erased")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Erased(CancellationToken cancellationToken = default)
    {
        var deviceToken = SessionAuthenticationHandler.GetDeviceToken(Request);
        var token       = deviceToken ?? Request.Cookies[sessions.CookieName];
        var type = deviceToken is null
                       ? SessionTokenType.Cookie
                       : SessionTokenType.Device;

        if (string.IsNullOrEmpty(token) || await sessions.ConfirmErase(token, type, cancellationToken) is not {} userId)
            return NoContent();

        if (deviceToken is null)
        {
            sessions.DeleteCookie(Response);
            devices.Forget(Response, userId);
        }

        logger.LogInformation("A device of user {UserId} was erased.", userId);

        return NoContent();
    }

    /// <summary>
    ///     Returns the current user and session.
    /// </summary>
    [HttpGet("Me")]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public Task<IActionResult> Me(CancellationToken cancellationToken = default)
        => Task.FromResult<IActionResult>(Ok(new MeResponse
        {
            UserId      = UserId,
            UserName    = User.Identity?.Name ?? "",
            IsAdmin     = User.IsAdmin(),
            SessionId   = SessionId,
            SessionKind = SessionKind,
            FreshUntil  = sessions.GetFreshUntil(User.GetReauthenticatedAt())
        }));

    /// <summary>
    ///     Confirms the password, or a code when two-factor authentication is on, so admin actions are allowed for <c>Auth:ReauthenticationMinutes</c>.
    /// </summary>
    [HttpPost("Reauthenticate")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ReauthenticateResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Reauthenticate([FromBody] ReauthenticateRequest request, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        var user   = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        if (await twoFactor.IsEnabled(userId, cancellationToken))
        {
            if (await CheckCode(userId, request.Code, true, cancellationToken) is {} codeError)
                return codeError;
        }
        else
        {
            var check = await passwords.Check(db,
                                              user,
                                              user.UserName,
                                              request.Password ?? "",
                                              true,
                                              cancellationToken);

            if (check.Status is PasswordCheckStatus.LockedOut)
                return LockedOut(check.RetryAfter);

            if (check.Status is not PasswordCheckStatus.Valid)
                return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidPassword, "The password is wrong.");
        }

        return Ok(new ReauthenticateResponse { ValidUntil = await sessions.Reauthenticate(SessionId, cancellationToken) });
    }

    /// <summary>
    ///     The error for a missing or wrong two-factor code, or null when it was right.
    /// </summary>
    private async Task<IActionResult?> CheckCode(uint userId, string? code, bool isTrusted, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(code)
               ? Error(StatusCodes.Status403Forbidden, ErrorCodes.TwoFactorRequired, "A two-factor code is required.")
               : CodeError(await twoFactor.Check(userId, code, isTrusted, cancellationToken));
}