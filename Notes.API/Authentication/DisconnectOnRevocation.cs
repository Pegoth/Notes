using Notes.API.Interfaces;
using Notes.API.Utils;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace Notes.API.Authentication;

/// <summary>
///     An AI app that revokes its refresh token (its own "disconnect") also ends the connection, so it disappears from Settings.
/// </summary>
public class DisconnectOnRevocation(ISessionService sessions, ILogger<DisconnectOnRevocation> logger) : IOpenIddictServerHandler<HandleRevocationRequestContext>
{
    public static OpenIddictServerHandlerDescriptor Descriptor { get; } = OpenIddictServerHandlerDescriptor.CreateBuilder<HandleRevocationRequestContext>()
                                                                                                           .UseSingletonHandler<DisconnectOnRevocation>()
                                                                                                           .SetOrder(OpenIddictServerHandlers.Revocation.RevokeToken.Descriptor.Order + 500)
                                                                                                           .SetType(OpenIddictServerHandlerType.Custom)
                                                                                                           .Build();

    public async ValueTask HandleAsync(HandleRevocationRequestContext context)
    {
        if (context.GenericTokenPrincipal is not {} principal || !principal.HasTokenType(TokenTypeIdentifiers.RefreshToken) || principal.GetSessionId() is not {} sessionId)
            return;

        if (await sessions.Revoke(s => s.Id == sessionId, context.CancellationToken) > 0)
            logger.LogInformation("The AI app of session {SessionId} disconnected itself.", sessionId);
    }
}