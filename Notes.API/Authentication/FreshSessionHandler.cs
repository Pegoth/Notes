using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Notes.API.Interfaces;

namespace Notes.API.Authentication;

public class FreshSessionHandler(ISessionService sessions) : AuthorizationHandler<FreshSessionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, FreshSessionRequirement requirement)
    {
        var value = context.User.FindFirst(SessionClaims.ReauthenticatedAt)?.Value;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var reauthenticatedAt) && sessions.IsFresh(reauthenticatedAt))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}