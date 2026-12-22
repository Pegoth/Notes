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
using Notes.API.Models.Passkeys.Enums;
using Notes.API.Models.Requests.Auth;
using Notes.API.Models.Requests.Auth.Sub;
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
    PasskeyService          passkeys,
    KnownDeviceService      devices,
    ILogger<AuthController> logger
) : ControllerWithPasswordBase(db, passwords, twoFactor)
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
        var user               = await DB.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken);

        // Logged instead of the name as typed, which can hold line breaks, or a password typed into the wrong field
        var ipAddress = HttpContext.GetClientIpAddress();

        // Strangers' failed logins don't lock out the devices that the user has logged in on
        var deviceKnownSince = user is null
                                   ? null
                                   : devices.GetKnownSince(Request, user.Id);

        var isKnownDevice = deviceKnownSince is not null;

        var check = await Passwords.Check(DB,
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
        if (await TwoFactor.IsEnabled(user.Id, cancellationToken) && await CheckCode(user.Id, request.Code, isKnownDevice, cancellationToken) is {} codeError)
            return codeError;

        return await CreateLogin(user,
                                 request.Kind,
                                 request.DeviceName,
                                 deviceKnownSince,
                                 "the password",
                                 cancellationToken);
    }

    /// <summary>
    ///     Starts a login with a passkey: returns what the browser asks for one with. The passkey tells whose it is, so no user name is needed.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("Passkey/Options")]
    [PasskeysOnly]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType<PasskeyOptionsResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> PasskeyOptions(CancellationToken cancellationToken = default)
        => Ok(await passkeys.StartLogin(HttpContext));

    /// <summary>
    ///     Checks the passkey, creates a web or app session and sets the session cookie, like the login with a password. A user with two-factor authentication also needs
    ///     a code, unless they turned that off for passkeys.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("Passkey")]
    [PasskeysOnly]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> PasskeyLogin([FromBody] PasskeyLoginRequest request, CancellationToken cancellationToken = default)
    {
        using var activity = Telemetry.StartActivity("auth.login_passkey");

        if (request.Kind is not (SessionKind.Web or SessionKind.App))
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "Kind must be Web or App.");

        var check = await passkeys.Check(PasskeyPurpose.Login, null, request.Passkey, HttpContext, cancellationToken);
        if (check.User is not {} user)
            return PasskeyError(check.ErrorCode);

        var deviceKnownSince = devices.GetKnownSince(Request, user.Id);
        if (await TwoFactor.AsksAfterPasskey(user.Id, cancellationToken) is true
         && await CheckCode(user.Id, request.Code, deviceKnownSince is not null, cancellationToken) is {} codeError)
            return codeError;

        // Only now, so the same answer can come again with the code
        if (!await passkeys.Use(check, cancellationToken))
            return PasskeyError(ErrorCodes.PasskeyExpired);

        return await CreateLogin(user,
                                 request.Kind,
                                 request.DeviceName,
                                 deviceKnownSince,
                                 "a passkey",
                                 cancellationToken);
    }

    /// <summary>
    ///     Creates the session of a login that was checked, and sets the cookies.
    /// </summary>
    private async Task<IActionResult> CreateLogin
    (
        UserDbo           user,
        SessionKind       kind,
        string?           deviceName,
        DateTime?         deviceKnownSince,
        string            method,
        CancellationToken cancellationToken
    )
    {
        var session = await sessions.CreateLogin(user.Id,
                                                 kind,
                                                 deviceName,
                                                 Request.Headers.UserAgent.ToString(),
                                                 HttpContext.GetClientIpAddress(),
                                                 deviceKnownSince,
                                                 cancellationToken);

        sessions.AppendCookie(Response, session.Token, session.ExpiresAt);
        devices.Remember(Response, user.Id, session.DeviceKnownSince);

        logger.LogInformation("User {UserId} logged in with {LoginMethod}: {SessionKind} session {SessionId}.", user.Id, method, kind, session.SessionId);

        return Ok(new MeResponse
        {
            UserId      = user.Id,
            UserName    = user.UserName,
            IsAdmin     = user.IsAdmin,
            SessionId   = session.SessionId,
            SessionKind = kind,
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
    ///     Starts confirming with a passkey: returns what the browser asks for one of the user's passkeys with.
    /// </summary>
    [HttpPost("Reauthenticate/Options")]
    [PasskeysOnly]
    [ProducesResponseType<PasskeyOptionsResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status404NotFound, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> ReauthenticateOptions(CancellationToken cancellationToken = default)
        => await GetUser(cancellationToken) is {} user
               ? Ok(await passkeys.StartReauthentication(user, SessionId, HttpContext))
               : Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

    /// <summary>
    ///     Confirms the password, a code when two-factor authentication is on, or a passkey instead of both, so admin actions are allowed for
    ///     <c>Auth:ReauthenticationMinutes</c>.
    /// </summary>
    [HttpPost("Reauthenticate")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ReauthenticateResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Reauthenticate([FromBody] ReauthenticateRequest request, CancellationToken cancellationToken = default)
    {
        if (await GetUser(cancellationToken) is not {} user)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        var error = request.Passkey is not null
                        ? await CheckPasskey(user, request.Passkey, cancellationToken)
                        : await TwoFactor.IsEnabled(user.Id, cancellationToken)
                            ? await CheckCode(user.Id, request.Code, true, cancellationToken)
                            : await CheckPassword(user, request.Password ?? "", cancellationToken);

        return error ?? Ok(new ReauthenticateResponse { ValidUntil = await sessions.Reauthenticate(SessionId, cancellationToken) });
    }

    /// <summary>
    ///     The error for a passkey that doesn't confirm the current user, or null when it does.
    /// </summary>
    private async Task<IActionResult?> CheckPasskey(UserDbo user, PasskeyAnswerData answer, CancellationToken cancellationToken)
    {
        var check = await passkeys.Check(PasskeyPurpose.Reauthenticate, SessionId, answer, HttpContext, cancellationToken);
        if (check.ErrorCode is not null || check.User?.Id != user.Id)
            return PasskeyError(check.ErrorCode);

        return await passkeys.Use(check, cancellationToken)
                   ? null
                   : PasskeyError(ErrorCodes.PasskeyExpired);
    }
}