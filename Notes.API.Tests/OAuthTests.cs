using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;
using OpenIddict.EntityFrameworkCore.Models;
using static Notes.API.Tests.Infrastructure.ConnectorExtensions;

namespace Notes.API.Tests;

/// <summary>
///     The sign-in of AI apps: the authorization endpoint, the consent page's ticket and the tokens.
/// </summary>
public class OAuthTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Dictionary<string, string> Off = new() { ["Mcp:Enabled"] = "false" };

    #region Discovery
    [Fact]
    public async Task Metadata_NamesThisServer()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);

        foreach (var path in new[] { "/.well-known/oauth-protected-resource", "/.well-known/oauth-protected-resource/mcp" })
        {
            var resource = await client.GetJson<JsonElement>(path);
            Assert.Equal(McpUrl, resource.GetProperty("resource").GetString());
            Assert.Equal(PublicUrl + "/", resource.GetProperty("authorization_servers")[0].GetString());
        }

        foreach (var path in new[] { "/.well-known/oauth-authorization-server", "/.well-known/openid-configuration" })
        {
            var server = await client.GetJson<JsonElement>(path);
            Assert.Equal(PublicUrl + "/", server.GetProperty("issuer").GetString());
            Assert.Equal(PublicUrl + "/api/OAuth/Authorize", server.GetProperty("authorization_endpoint").GetString());
            Assert.Equal(PublicUrl + "/api/OAuth/Token", server.GetProperty("token_endpoint").GetString());
            Assert.Equal(PublicUrl + "/api/OAuth/Revoke", server.GetProperty("revocation_endpoint").GetString());
            Assert.Equal(["S256"], server.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(m => m.GetString()));
            Assert.Contains("none", server.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(m => m.GetString()));
        }
    }

    [Fact]
    public async Task Endpoints_AreRateLimited()
    {
        await using var factory   = new NotesApiFactory();
        var             client    = factory.CreateApiClient();
        var             responses = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => client.Get("/.well-known/oauth-authorization-server")));

        // OpenIddict answers inside the authentication, before the API's own limits
        await responses.First(r => r.StatusCode != HttpStatusCode.OK).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

    [Fact]
    public async Task Off_EverythingIsMissing()
    {
        await using var factory = new NotesApiFactory(settings: Off);
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        Assert.Equal(HttpStatusCode.NotFound, (await client.Get("/.well-known/oauth-protected-resource/mcp")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.Get("/.well-known/oauth-authorization-server")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.Get("/mcp")).StatusCode);
        await (await client.Get(AuthorizeUrl())).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await (await client.ExchangeRaw("code")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await (await client.Get("/api/Connections/Request?clientId=claude")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await (await client.ApproveRaw()).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        // The web app asks for this one to know whether to show the card
        var connections = await client.GetConnections();
        Assert.False(connections.Enabled);
        Assert.Null(connections.McpUrl);
    }
    #endregion

    #region Authorizing
    [Fact]
    public async Task SignIn_GivesTokensOfTheNewConnection()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        var             app     = factory.CreateApiClient(clientHeader: false);
        await browser.LoginAsAdmin();

        // Without a ticket it goes to the consent page with the same request
        var consent = (await browser.Get(AuthorizeUrl())).ReadRedirect("/connect");
        Assert.Equal(ClaudeId, consent["client_id"]);
        Assert.Equal(ClaudeRedirect, consent["redirect_uri"]);
        Assert.Equal(Challenge, consent["code_challenge"]);
        Assert.Equal(State, consent["state"]);

        var tokens = await (await app.ExchangeRaw(await browser.GetCode(name: " My Claude "))).ReadTokens();
        Assert.InRange(tokens.ExpiresIn, 3598, 3600);
        Assert.Equal(["notes", "offline_access"], tokens.Scope.Split(' ').Order());

        var connection = Assert.Single((await browser.GetConnections()).Connections);
        Assert.Equal("My Claude", connection.Name);
        Assert.Equal(ClaudeId, connection.ClientId);
        Assert.Equal("Claude", connection.ClientName);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime.AddDays(180), connection.ExpiresAt, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData("client_id", "unknown", "client")]
    [InlineData("client_id", null, "client")]
    [InlineData("redirect_uri", "https://evil.example.com/callback", "request")]
    [InlineData("redirect_uri", null, "request")]
    [InlineData("code_challenge", null, "request")]
    [InlineData("code_challenge_method", "plain", "request")]
    [InlineData("code_challenge_method", null, "request")]
    [InlineData("resource", "https://other.example.com/mcp", "request")]
    [InlineData("scope", "everything", "request")]
    [InlineData("response_type", "token", "request")]
    public async Task RefusedRequest_ShowsAnErrorHere(string parameter, string? value, string error)
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        // Not even an approval helps, and the browser isn't sent to an address that wasn't checked
        var ticket = await browser.Approve();
        var query  = (await browser.Get(AuthorizeUrl(changes: [(parameter, value), ("ticket", ticket)]))).ReadRedirect("/connect");
        Assert.Equal(error, Assert.Single(query).Value);
        Assert.Empty((await browser.GetConnections()).Connections);
    }

    [Fact]
    public async Task Denied_TellsTheApp()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var query = (await browser.Get(AuthorizeUrl(changes: ("denied", "true")))).ReadRedirect(ClaudeRedirect);
        Assert.Equal("access_denied", query["error"]);
        Assert.Equal(State, query["state"]);
    }

    [Fact]
    public async Task LoopbackAddress_MatchesAnyPort()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var tokens = await browser.Connect(clientId: "claude-code", redirectUri: "http://localhost:8123/callback");
        Assert.NotEmpty(tokens.AccessToken);

        var query = (await browser.Get(AuthorizeUrl("claude-code", "http://localhost:8123/other"))).ReadRedirect("/connect");
        Assert.Equal("request", query["error"]);
    }

    [Fact]
    public async Task ConfiguredApp_SignsInWithItsSecret()
    {
        const string redirect = "https://chat.example.com/oauth/callback";
        const string secret   = "a-test-secret";

        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>
        {
            ["Mcp:Clients:openwebui:Name"]           = "Open WebUI",
            ["Mcp:Clients:openwebui:RedirectUris:0"] = redirect,
            ["Mcp:Clients:openwebui:Secret"]         = secret
        });

        var browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();
        Assert.Contains((await browser.GetConnections()).Clients, c => c is { Id: "openwebui", Name: "Open WebUI" });

        var code = await browser.GetCode(clientId: "openwebui", redirectUri: redirect);
        await (await browser.ExchangeRaw(code, "openwebui", redirect)).AssertOAuthError("invalid_client");
        await (await browser.ExchangeRaw(code, "openwebui", redirect, secret: "wrong")).AssertOAuthError("invalid_client");
        Assert.NotEmpty((await (await browser.ExchangeRaw(code, "openwebui", redirect, secret: secret)).ReadTokens()).AccessToken);
    }
    #endregion

    #region Tickets
    [Fact]
    public async Task Ticket_WorksOnce()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var url = AuthorizeUrl(changes: ("ticket", await browser.Approve()));
        Assert.True((await browser.Get(url)).ReadRedirect(ClaudeRedirect).ContainsKey("code"));

        var again = (await browser.Get(url)).ReadRedirect("/connect");
        Assert.Equal("true", again["expired"]);
        Assert.False(again.ContainsKey("ticket"));
        Assert.Single((await browser.GetConnections()).Connections);
    }

    [Fact]
    public async Task Ticket_Expires()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var ticket = await browser.Approve();
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal("true", (await browser.Get(AuthorizeUrl(changes: ("ticket", ticket)))).ReadRedirect("/connect")["expired"]);
    }

    [Fact]
    public async Task Ticket_IsForItsOwnSessionAndRequest()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        var             other   = factory.CreateApiClient();
        var             guest   = factory.CreateApiClient();
        await browser.LoginAsAdmin();
        await other.LoginAsAdmin();

        var ticket = await browser.Approve();
        Assert.Equal("true", (await other.Get(AuthorizeUrl(changes: ("ticket", ticket)))).ReadRedirect("/connect")["expired"]);
        Assert.Equal("true", (await guest.Get(AuthorizeUrl(changes: ("ticket", ticket)))).ReadRedirect("/connect")["expired"]);

        // Another app, and another PKCE challenge
        Assert.Equal("true", (await browser.Get(AuthorizeUrl("claude-code", "http://localhost:1234/callback", ("ticket", ticket)))).ReadRedirect("/connect")["expired"]);
        Assert.Equal("true", (await browser.Get(AuthorizeUrl(changes: [("ticket", ticket), ("code_challenge", new string('a', 43))]))).ReadRedirect("/connect")["expired"]);

        // None of them used it up
        Assert.True((await browser.Get(AuthorizeUrl(changes: ("ticket", ticket)))).ReadRedirect(ClaudeRedirect).ContainsKey("code"));
    }
    #endregion

    #region Tokens
    [Fact]
    public async Task Code_NeedsItsVerifierAndWorksOnce()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var code = await browser.GetCode();
        await (await browser.ExchangeRaw(code, verifier: new('a', 43))).AssertOAuthError("invalid_grant");
        await (await browser.ExchangeRaw(code, "chatgpt")).AssertOAuthError("invalid_grant");

        var tokens = await (await browser.ExchangeRaw(code)).ReadTokens();
        await (await browser.ExchangeRaw(code)).AssertOAuthError("invalid_grant");

        // A code used twice may have been stolen, so its tokens stop working too
        await (await browser.RefreshRaw(tokens.RefreshToken)).AssertOAuthError("invalid_grant");
    }

    [Fact]
    public async Task Code_Expires()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var code = await browser.GetCode();
        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        await (await browser.ExchangeRaw(code)).AssertOAuthError("invalid_grant");
    }

    [Fact]
    public async Task Refresh_KeepsTheConnectionAlive()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        var             app     = factory.CreateApiClient(clientHeader: false);
        await browser.LoginAsAdmin();

        // Longer than the lifetime of 180 days in all
        var tokens = await browser.Connect();
        for (var i = 0; i < 3; i++)
        {
            factory.Clock.Advance(TimeSpan.FromDays(100));
            tokens = await (await app.RefreshRaw(tokens.RefreshToken)).ReadTokens();
        }

        factory.Clock.Advance(TimeSpan.FromDays(181));
        await (await app.RefreshRaw(tokens.RefreshToken)).AssertOAuthError("invalid_grant");
    }

    [Fact]
    public async Task Refresh_StopsWhenDisconnected()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        var tokens = await browser.Connect();
        var id     = Assert.Single((await browser.GetConnections()).Connections).Id;
        Assert.Equal(HttpStatusCode.NoContent, (await browser.Delete($"/api/Connections/{id}")).StatusCode);
        await (await browser.RefreshRaw(tokens.RefreshToken)).AssertOAuthError("invalid_grant");
    }

    [Fact]
    public async Task RevokedRefreshToken_EndsTheConnection()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        var             app     = factory.CreateApiClient(clientHeader: false);
        await browser.LoginAsAdmin();

        var tokens = await browser.Connect();
        var response = await app.PostAsync("/api/OAuth/Revoke",
                                           new FormUrlEncodedContent(new Dictionary<string, string>
                                           {
                                               ["token"]     = tokens.RefreshToken,
                                               ["client_id"] = ClaudeId
                                           }),
                                           Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty((await browser.GetConnections()).Connections);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("a test key")]
    public async Task Tokens_SurviveARestart(string? databaseKey)
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            string       refreshToken;
            DateTimeOffset now;
            await using (var factory = new NotesApiFactory(databaseKey, directory))
            {
                var browser = factory.CreateApiClient();
                await browser.LoginAsAdmin();
                refreshToken = (await browser.Connect()).RefreshToken;
                now          = factory.Clock.GetUtcNow();
            }

            await using (var factory = new NotesApiFactory(databaseKey, directory))
            {
                factory.Clock.Advance(now - factory.Clock.GetUtcNow() + TimeSpan.FromMinutes(1));
                var app = factory.CreateApiClient(clientHeader: false);
                Assert.NotEmpty((await (await app.RefreshRaw(refreshToken)).ReadTokens()).AccessToken);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task RemovedApp_LosesItsConnections()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            const string redirect = "http://127.0.0.1/done";
            await using (var factory = new NotesApiFactory(directory: directory,
                                                           settings: new Dictionary<string, string> { ["Mcp:Clients:mine:RedirectUris:0"] = redirect }))
            {
                var browser = factory.CreateApiClient();
                await browser.LoginAsAdmin();
                await browser.Connect(clientId: "mine", redirectUri: redirect);
                await browser.Connect();
                Assert.Equal(2, (await browser.GetConnections()).Connections.Length);
            }

            await using (var factory = new NotesApiFactory(directory: directory))
            {
                var browser = factory.CreateApiClient();
                await browser.LoginAsAdmin();
                Assert.Equal(ClaudeId, Assert.Single((await browser.GetConnections()).Connections).ClientId);
                Assert.Equal("client", (await browser.Get(AuthorizeUrl("mine", redirect))).ReadRedirect("/connect")["error"]);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
    #endregion

    [Fact]
    public async Task Maintenance_DeletesOldTokens()
    {
        await using var factory = new NotesApiFactory();
        var             browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();
        var maintenance = factory.Services.GetRequiredService<IMaintenanceService>();

        var kept = await browser.Connect(name: "Kept");
        await browser.Connect(name: "Gone");
        var gone = (await browser.GetConnections()).Connections.Single(c => c.Name == "Gone");
        await browser.Delete($"/api/Connections/{gone.Id}");

        // Nothing yet: a sign-in on its way has no connection either
        await maintenance.Run(Ct);
        Assert.Equal(2, await CountAuthorizations());

        factory.Clock.Advance(TimeSpan.FromHours(2));
        await maintenance.Run(Ct);
        Assert.Equal(1, await CountAuthorizations());
        await (await browser.RefreshRaw(kept.RefreshToken)).ReadTokens();

        // The used refresh token goes after 14 days
        factory.Clock.Advance(TimeSpan.FromDays(15));
        await maintenance.Run(Ct);
        await using var db = factory.CreateDbContext();
        Assert.Equal(1, await db.Set<OpenIddictEntityFrameworkCoreToken>().CountAsync(Ct));

        async Task<int> CountAuthorizations()
        {
            await using var context = factory.CreateDbContext();
            return await context.Set<OpenIddictEntityFrameworkCoreAuthorization>().CountAsync(Ct);
        }
    }
}
