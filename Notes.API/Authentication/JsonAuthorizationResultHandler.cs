using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Notes.API.Interfaces;
using Notes.API.Utils;

namespace Notes.API.Authentication;

/// <summary>
///     Answers failed authorization with an <see cref="Models.Responses.ErrorResponse" /> body instead of a challenge or forbid. Only AI apps get a real challenge,
///     because its <c>WWW-Authenticate</c> header tells them where to sign in.
/// </summary>
public class JsonAuthorizationResultHandler(ISessionService sessions) : IAuthorizationMiddlewareResultHandler
{
    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            await next(context);
            return;
        }

        if (authorizeResult.Challenged && policy.AuthenticationSchemes.Contains(SessionSchemes.Connector))
        {
            await context.ChallengeAsync(SessionSchemes.Connector);
            return;
        }

        if (authorizeResult.Challenged)
        {
            if (context.Items.ContainsKey(SessionAuthenticationHandler.EraseRequestedItem))
            {
                await context.Response.WriteError(StatusCodes.Status401Unauthorized, ErrorCodes.DeviceErased, "The user asked to delete the notes on this device.");
                return;
            }

            // Drop a cookie that no longer maps to a session
            if (context.Items.ContainsKey(SessionAuthenticationHandler.InvalidCookieItem))
                sessions.DeleteCookie(context.Response);

            await context.Response.WriteError(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);
            return;
        }

        // Ask for the password only when freshness is all that is missing
        var failed = authorizeResult.AuthorizationFailure?.FailedRequirements.ToList() ?? [];
        var code = failed.Count > 0 && failed.All(r => r is FreshSessionRequirement)
                       ? ErrorCodes.ReauthenticationRequired
                       : ErrorCodes.Forbidden;

        await context.Response.WriteError(StatusCodes.Status403Forbidden, code);
    }
}