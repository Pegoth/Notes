using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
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
    ILogger<AuthController> logger
) : ControllerWithUserBase
{
    /// <summary>
    ///     Checks the credentials, creates a web or app session and sets the session cookie.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("Login")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken = default)
    {
        using var activity = Telemetry.StartActivity("auth.login");

        if (request.Kind is not (SessionKind.Web or SessionKind.App))
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidRequest, "Kind must be Web or App.");

        var normalizedUserName = UserDbo.Normalize(request.UserName);
        var user               = await db.Users.FirstOrDefaultAsync(u => u.NormalizedUserName == normalizedUserName, cancellationToken);

        var check = await passwords.Check(db, user, request.UserName, request.Password, cancellationToken);
        if (check.Status is PasswordCheckStatus.LockedOut)
        {
            logger.LogWarning("Login refused for locked out user name {UserName}.", request.UserName);
            return LockedOut(check.RetryAfter);
        }

        if (check.Status is not PasswordCheckStatus.Valid || user is null)
        {
            logger.LogInformation("Failed login for user name {UserName}.", request.UserName);
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.InvalidCredentials, "The user name or password is wrong.");
        }

        var session = await sessions.Create(user.Id,
                                            request.Kind,
                                            null,
                                            request.DeviceName,
                                            Request.Headers.UserAgent.ToString(),
                                            HttpContext.GetClientIpAddress(),
                                            cancellationToken);

        sessions.AppendCookie(Response, session.Token, session.ExpiresAt);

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
    ///     Confirms the password, so admin actions are allowed for <c>Auth:ReauthenticationMinutes</c>.
    /// </summary>
    [HttpPost("Reauthenticate")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [Consumes(MediaTypeNames.Application.Json)]
    [ProducesResponseType<ReauthenticateResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.Json)]
    public async Task<IActionResult> Reauthenticate([FromBody] ReauthenticateRequest request, CancellationToken cancellationToken = default)
    {
        var userId = UserId;
        var user   = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return Error(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        var check = await passwords.Check(db, user, user.UserName, request.Password, cancellationToken);
        if (check.Status is PasswordCheckStatus.LockedOut)
            return LockedOut(check.RetryAfter);

        if (check.Status is not PasswordCheckStatus.Valid)
            return Error(StatusCodes.Status400BadRequest, ErrorCodes.InvalidPassword, "The password is wrong.");

        return Ok(new ReauthenticateResponse { ValidUntil = await sessions.Reauthenticate(SessionId, cancellationToken) });
    }
}