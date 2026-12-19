using Microsoft.EntityFrameworkCore;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Connections;
using Notes.Persistence;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Notes.API.Services;

/// <summary>
///     Brings OpenIddict's applications in line with the built-in and configured AI apps. Runs at startup.
/// </summary>
public class ConnectorClientSync
(
    NotesDbContext                db,
    IOpenIddictApplicationManager applications,
    ISessionService               sessions,
    McpConfig                     config,
    ILogger<ConnectorClientSync>  logger
)
{
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var clients = config.GetClients();
        foreach (var client in clients)
        {
            var descriptor = GetDescriptor(client);
            if (await applications.FindByClientIdAsync(client.Id, cancellationToken) is { } application)
                await applications.UpdateAsync(application, descriptor, cancellationToken);
            else
                await applications.CreateAsync(descriptor, cancellationToken);
        }

        // Apps taken out of the configuration lose their connections too
        var clientIds = clients.Select(c => c.Id).ToList();
        var removed   = new List<object>();
        await foreach (var application in applications.ListAsync(cancellationToken: cancellationToken))
            if (await applications.GetClientIdAsync(application, cancellationToken) is not { } clientId || !clientIds.Contains(clientId))
                removed.Add(application);

        foreach (var application in removed)
        {
            logger.LogInformation("The AI app {ClientId} is no longer configured.", await applications.GetClientIdAsync(application, cancellationToken));
            await applications.DeleteAsync(application, cancellationToken);
        }

        var sessionIds = await db.Connections
                                 .Where(c => c.ClientId != null && !clientIds.Contains(c.ClientId))
                                 .Select(c => c.SessionId)
                                 .ToListAsync(cancellationToken);

        if (sessionIds.Count > 0)
            logger.LogInformation("Disconnected {Count} connections of AI apps that are no longer configured.", await sessions.Revoke(s => sessionIds.Contains(s.Id), cancellationToken));
    }

    private static OpenIddictApplicationDescriptor GetDescriptor(ConnectorClient client)
    {
        var redirectUris = client.RedirectUris.Select(u => new Uri(u)).ToList();
        var descriptor = new OpenIddictApplicationDescriptor
        {
            // Only native apps may use any port on a loopback address
            ApplicationType = redirectUris.Any(u => u.IsLoopback)
                                  ? ApplicationTypes.Native
                                  : ApplicationTypes.Web,
            ClientId     = client.Id,
            ClientSecret = client.Secret,
            ClientType = client.Secret is null
                             ? ClientTypes.Public
                             : ClientTypes.Confidential,
            ConsentType = ConsentTypes.Explicit,
            DisplayName = client.Name,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Scope + ConnectorDefaults.Scope
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange }
        };

        descriptor.RedirectUris.UnionWith(redirectUris);

        return descriptor;
    }
}
