using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Notes.API.Authentication;
using Notes.API.Models.Configs;
using Notes.API.Models.Connections;
using Notes.API.Services;
using Notes.Persistence;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Notes.API.Utils;

/// <summary>
///     Sets up what AI apps connect with. Only called when <c>Mcp:Enabled</c> is set.
/// </summary>
public static class ConnectorSetup
{
    private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromHours(1);

    private static readonly TimeSpan AuthorizationCodeLifetime = TimeSpan.FromMinutes(5);

    private static bool IsOAuthPath(PathString path)
        => path.StartsWithSegments(ConnectorDefaults.OAuthPath) || path.StartsWithSegments(ConnectorDefaults.WellKnownPath);

    extension(IServiceCollection services)
    {
        /// <summary>
        ///     The OAuth server, and the authentication of AI apps on the MCP endpoint.
        /// </summary>
        public void AddConnectors(McpConfig config, AuthConfig auth)
        {
            var publicUri = config.GetPublicUri();

            services.AddSingleton<ConnectorKeys>()
                    .AddSingleton<IConfigureOptions<OpenIddictServerOptions>>(sp => sp.GetRequiredService<ConnectorKeys>())
                    .AddScoped<ConnectorClientSync>();

            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ConnectorAuthenticationHandler>(SessionSchemes.Connector, null);

            services.AddOpenIddict()
                    .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<NotesDbContext>())
                    .AddServer(options =>
                     {
                         options.SetIssuer(publicUri)
                                .SetAuthorizationEndpointUris(ConnectorDefaults.AuthorizationPath[1..])
                                .SetTokenEndpointUris(ConnectorDefaults.TokenPath[1..])
                                .SetRevocationEndpointUris(ConnectorDefaults.RevocationPath[1..])
                                .AllowAuthorizationCodeFlow()
                                .AllowRefreshTokenFlow()
                                .RequireProofKeyForCodeExchange()
                                .RegisterScopes(ConnectorDefaults.Scope, Scopes.OfflineAccess)
                                .RegisterResources(config.GetMcpUrl())
                                .IgnoreResourcePermissions()
                                .SetAccessTokenLifetime(AccessTokenLifetime)
                                .SetAuthorizationCodeLifetime(AuthorizationCodeLifetime)
                                .SetRefreshTokenLifetime(TimeSpan.FromDays(auth.ConnectorSessionDays ?? SessionService.DefaultConnectorSessionDays))
                                .AddEventHandler(DisconnectOnRevocation.Descriptor)
                                .Configure(o =>
                                 {
                                     // Plain PKCE protects nothing, and most AI apps are public clients
                                     o.CodeChallengeMethods.Clear();
                                     o.CodeChallengeMethods.Add(CodeChallengeMethods.Sha256);
                                     o.ClientAuthenticationMethods.UnionWith([
                                         ClientAuthenticationMethods.None,
                                         ClientAuthenticationMethods.ClientSecretBasic,
                                         ClientAuthenticationMethods.ClientSecretPost
                                     ]);
                                 });

                         var host = options.UseAspNetCore()
                                           .EnableAuthorizationEndpointPassthrough()
                                           .EnableTokenEndpointPassthrough()
                                           .EnableErrorPassthrough();

                         // Only a loopback address may be plain http (McpConfig.Validate)
                         if (publicUri.Scheme == Uri.UriSchemeHttp)
                             host.DisableTransportSecurityRequirement();
                     })
                    .AddValidation(options =>
                     {
                         options.UseLocalServer();
                         options.AddAudiences(config.GetMcpUrl())
                                .EnableTokenEntryValidation();

                         options.UseAspNetCore()
                                .DisableAccessTokenExtractionFromBodyForm()
                                .DisableAccessTokenExtractionFromQueryString();
                     });
        }
    }

    extension(IApplicationBuilder app)
    {
        /// <summary>
        ///     Gives requests of AI apps the public address, which the OAuth server builds its own from. Without it they would depend on the reverse proxy's headers.
        /// </summary>
        public void UsePublicAddress(McpConfig config)
        {
            var publicUri = config.GetPublicUri();
            app.Use((context, next) =>
            {
                var request = context.Request;
                if (IsOAuthPath(request.Path) || request.Path.StartsWithSegments(ConnectorDefaults.McpPath))
                {
                    request.Scheme = publicUri.Scheme;
                    request.Host   = HostString.FromUriComponent(publicUri);
                }

                return next(context);
            });
        }

        /// <summary>
        ///     Limits the OAuth endpoints per IP. It must come before the authentication, which answers most of them itself.
        /// </summary>
        public void UseOAuthRateLimiter(Func<OnRejectedContext, CancellationToken, ValueTask> onRejected)
        {
            var options = new RateLimiterOptions
            {
                RejectionStatusCode = StatusCodes.Status429TooManyRequests,
                OnRejected          = onRejected,
                GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    RateLimitPartition.GetFixedWindowLimiter(context.GetClientIpAddress() ?? "",
                                                             _ => new()
                                                             {
                                                                 PermitLimit = 10,
                                                                 Window      = TimeSpan.FromSeconds(1)
                                                             }))
            };

            app.UseWhen(context => IsOAuthPath(context.Request.Path), branch => branch.UseRateLimiter(options));
        }
    }
}
