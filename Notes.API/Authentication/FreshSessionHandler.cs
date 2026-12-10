using Microsoft.AspNetCore.Authorization;
using Notes.API.Interfaces;
using Notes.API.Utils;

namespace Notes.API.Authentication;

public class FreshSessionHandler(ISessionService sessions) : AuthorizationHandler<FreshSessionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, FreshSessionRequirement requirement)
    {
        if (sessions.IsFresh(context.User.GetReauthenticatedAt()))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}