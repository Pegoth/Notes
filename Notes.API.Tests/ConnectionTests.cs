using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Configs;
using Notes.API.Models.Requests.Connections.Sub;
using Notes.API.Models.Responses.Account.Sub;
using Notes.API.Models.Responses.Connections;
using Notes.API.Models.Responses.Connections.Sub;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;
using static Notes.API.Tests.Infrastructure.ConnectorExtensions;

namespace Notes.API.Tests;

/// <summary>
///     The connections API: consent data, access tokens, permissions and disconnecting.
/// </summary>
public class ConnectionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    #region Password
    [Fact]
    public async Task GivingAccess_NeedsARecentPassword()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var connection = (await client.CreateAccessToken()).Connection;

        factory.Clock.Advance(TimeSpan.FromMinutes(2));

        await (await client.Get("/api/Connections/Request?clientId=claude")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);
        await (await client.ApproveRaw()).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);
        await (await client.PostJson("/api/Connections/Token", NewConnection())).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);
        await (await client.PutJson($"/api/Connections/{connection.Id}", NewConnection())).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);

        // Looking and disconnecting don't
        Assert.Single((await client.GetConnections()).Connections);
        Assert.Equal(HttpStatusCode.NoContent, (await client.Delete($"/api/Connections/{connection.Id}")).StatusCode);

        await client.PostJson("/api/Auth/Reauthenticate", new { password = NotesApiFactory.AdminPassword });
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Connections/Request?clientId=claude")).StatusCode);
    }

    [Fact]
    public async Task EveryEndpoint_NeedsALogin()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        await (await client.Get("/api/Connections")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await client.Get("/api/Connections/Request?clientId=claude")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await client.ApproveRaw()).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await client.PostJson("/api/Connections/Token", NewConnection())).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await client.Delete("/api/Connections/1")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }
    #endregion

    #region Consent
    [Fact]
    public async Task Request_ListsGroupsInOrderAndEarlierConnections()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var second  = Guid.NewGuid();
        var first   = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        await client.Push([Changes.Group(second, "Second", sortKey: "a2"), Changes.Group(first, "First", sortKey: "a1"), Changes.Group(deleted, "Deleted", sortKey: "a3")]);
        await client.Push([Changes.Group(deleted, "Deleted", 1, true)]);

        await client.Connect(Permissions(groups: (first, GroupAccess.None)));
        await client.Connect(clientId: "claude-code", redirectUri: "http://localhost:1/callback", name: "Other app");
        await client.CreateAccessToken();

        var request = await client.GetJson<ConnectionRequestResponse>("/api/Connections/Request?clientId=claude");
        Assert.Equal("Claude", request.Client.Name);
        Assert.Equal(["First", "Second"], request.Groups.Select(g => g.Name));

        var earlier = Assert.Single(request.Connections);
        Assert.Equal(first, Assert.Single(earlier.Permissions.Groups).GroupId);

        await (await client.Get("/api/Connections/Request?clientId=unknown")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await (await client.ApproveRaw(clientId: "unknown")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task SameAppAndName_ReplacesTheConnection()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var first = await client.Connect();
        await client.Connect(name: "Work");
        await client.CreateAccessToken(name: "Claude");
        var firstId = (await client.GetConnections()).Connections.Single(c => c is { Name: "Claude", ClientId: ClaudeId }).Id;

        await client.Connect(Permissions([]));

        var connections = (await client.GetConnections()).Connections;
        Assert.Equal(3, connections.Length);
        Assert.DoesNotContain(connections, c => c.Id == firstId);
        Assert.Empty(connections.Single(c => c is { Name: "Claude", ClientId: ClaudeId }).Permissions.Actions);
        await (await client.RefreshRaw(first.RefreshToken)).AssertOAuthError("invalid_grant");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\nb")]
    [InlineData(null)]
    public async Task BadName_IsRefused(string? name)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var body = new
        {
            name,
            permissions = Permissions()
        };

        await (await client.PostJson("/api/Connections/Token", body)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        await (await client.ApproveRaw(name: name!)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task BadPermissions_AreRefused()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var group = Guid.NewGuid();
        await AssertRefused(Permissions([(ConnectionAction) 99]));
        await AssertRefused(Permissions(otherGroups: (GroupAccess) 9));
        await AssertRefused(Permissions(groups: [(group, GroupAccess.Read), (group, GroupAccess.Full)]));
        await AssertRefused(new
        {
            actions     = Array.Empty<string>(),
            otherGroups = "Full",
            ungrouped   = "Full",
            groups      = new object?[] { null }
        });

        async Task AssertRefused(object permissions)
            => await (await client.PostJson("/api/Connections/Token",
                                            new
                                            {
                                                name = "Script",
                                                permissions
                                            })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }
    #endregion

    #region Access tokens
    [Fact]
    public async Task AccessToken_IsOnlyAConnectorToken()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var created = await client.CreateAccessToken(name: " Script ");
        Assert.StartsWith("notes_", created.Token);
        Assert.Equal("Script", created.Connection.Name);
        Assert.Null(created.Connection.ClientId);
        Assert.Null(created.Connection.ClientName);

        // Neither the token nor the session token in it opens the API
        var token = created.Token["notes_".Length..];
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClientWithToken(token).Get("/api/Sync?since=0")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClientWithToken(created.Token).Get("/api/Sync?since=0")).StatusCode);

        var bearer = factory.CreateApiClient(false);
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", created.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.Get("/api/Sync?since=0")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.Get("/api/Connections")).StatusCode);

        var widget = factory.CreateApiClient(false);
        widget.DefaultRequestHeaders.Authorization = new("Device", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await widget.Get("/api/Widget")).StatusCode);

        var sessions = factory.Services.GetRequiredService<ISessionService>();
        Assert.Null(await sessions.Validate(token, SessionTokenType.Cookie, Ct));
        Assert.Null(await sessions.Validate(token, SessionTokenType.Device, Ct));

        var session = (await sessions.Validate(token, SessionTokenType.Connector, Ct))?.Session;
        Assert.Equal(created.Connection.Id, session?.SessionId);
        Assert.Null(session?.ReauthenticatedAt);
    }

    [Fact]
    public async Task ConnectionById_IsNoOtherSession()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, _) = await client.LoginAsAdmin();
        var sessions = factory.Services.GetRequiredService<ISessionService>();
        var id       = (await client.CreateAccessToken()).Connection.Id;

        Assert.NotNull(await sessions.ValidateConnection(id, Ct));
        Assert.Null(await sessions.ValidateConnection(me.SessionId, Ct));
        Assert.Null(await sessions.ValidateConnection(9999, Ct));

        // Its last use is written every 5 minutes, and moves the expiry on
        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.True((await sessions.ValidateConnection(id, Ct))?.Renewed);
        Assert.False((await sessions.ValidateConnection(id, Ct))?.Renewed);

        factory.Clock.Advance(TimeSpan.FromDays(181));
        Assert.Null(await sessions.ValidateConnection(id, Ct));
    }
    #endregion

    #region Permissions
    [Fact]
    public async Task Update_ReplacesNameAndPermissions()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var (kept, changed, removed, unknown) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await client.Push([Changes.Group(kept, "Kept"), Changes.Group(changed, "Changed", sortKey: "a1"), Changes.Group(removed, "Removed", sortKey: "a2")]);

        var id = (await client.CreateAccessToken(Permissions(groups: [(kept, GroupAccess.None), (changed, GroupAccess.Read), (removed, GroupAccess.Read)]))).Connection.Id;

        // The access of a group that is gone stays, because its old note versions follow it
        await client.Push([Changes.Group(kept, "Kept", 1, true)]);

        var response = await client.PutJson($"/api/Connections/{id}",
                                            new
                                            {
                                                name = " Renamed ",
                                                permissions = Permissions([ConnectionAction.TickEntries, ConnectionAction.CreateNotes, ConnectionAction.TickEntries],
                                                                          GroupAccess.None,
                                                                          GroupAccess.Read,
                                                                          (changed, GroupAccess.Full),
                                                                          (unknown, GroupAccess.Full))
                                            });

        var connection = await response.ReadJson<ConnectionData>();
        Assert.Equal("Renamed", connection.Name);
        Assert.Equal([ConnectionAction.CreateNotes, ConnectionAction.TickEntries], connection.Permissions.Actions);
        Assert.Equal(GroupAccess.None, connection.Permissions.OtherGroups);
        Assert.Equal(GroupAccess.Read, connection.Permissions.Ungrouped);
        var group = Assert.Single(connection.Permissions.Groups);
        Assert.Equal((changed, GroupAccess.Full), (group.GroupId, group.Access));

        await using var db = factory.CreateDbContext();
        Assert.Equal(new[] { (kept, GroupAccess.None), (changed, GroupAccess.Full) }.OrderBy(g => g.Item1),
                     (await db.ConnectionGroups.Where(g => g.SessionId == id).ToListAsync(Ct)).Select(g => (g.GroupId, g.Access)).OrderBy(g => g.GroupId));
    }

    [Fact]
    public async Task OtherUsers_SeeAndChangeNothing()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             other   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("other", "password");
        await other.Login("other", "password");

        var group = Guid.NewGuid();
        await admin.Push([Changes.Group(group, "Private")]);
        var id = (await admin.CreateAccessToken()).Connection.Id;

        var connections = await other.GetConnections();
        Assert.Empty(connections.Connections);
        Assert.Empty(connections.Groups);
        await (await other.PutJson($"/api/Connections/{id}", NewConnection())).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await (await other.Delete($"/api/Connections/{id}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        // Another user's group can't be named
        Assert.Empty((await other.CreateAccessToken(Permissions(groups: (group, GroupAccess.Full)))).Connection.Permissions.Groups);
        Assert.Single((await admin.GetConnections()).Connections);
    }
    #endregion

    #region Ending
    [Fact]
    public async Task Disconnect_OnlyEndsConnections()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, _) = await client.LoginAsAdmin();
        var created = await client.CreateAccessToken();

        await (await client.Delete($"/api/Connections/{me.SessionId}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.NoContent, (await client.Delete($"/api/Connections/{created.Connection.Id}")).StatusCode);

        var sessions = factory.Services.GetRequiredService<ISessionService>();
        Assert.Null(await sessions.Validate(created.Token["notes_".Length..], SessionTokenType.Connector, Ct));

        await using var db = factory.CreateDbContext();
        Assert.Equal(0, await db.Connections.CountAsync(Ct));
    }

    [Fact]
    public async Task Connections_AreNotInTheSessionsList()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.CreateAccessToken();

        Assert.Equal(SessionKind.Web, Assert.Single(await client.GetJson<SessionData[]>("/api/Account/Sessions")).Kind);
    }

    [Fact]
    public async Task PasswordChange_DisconnectsEverything()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.CreateAccessToken();
        await client.Connect();

        var response = await client.PutJson("/api/Account/Password",
                                            new
                                            {
                                                currentPassword = NotesApiFactory.AdminPassword,
                                                newPassword     = "a new password"
                                            });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty((await client.GetConnections()).Connections);
    }
    #endregion

    #region Configuration
    [Theory]
    [InlineData("https://notes.example.com")]
    [InlineData("https://notes.example.com/")]
    [InlineData("https://notes.example.com:8443")]
    [InlineData("http://localhost:9853")]
    public void PublicUrl_Valid(string url)
    {
        var config = new McpConfig
        {
            Enabled   = true,
            PublicUrl = url
        };

        config.Validate();
        Assert.Equal(url.TrimEnd('/') + "/mcp", config.GetMcpUrl());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("notes.example.com")]
    [InlineData("http://notes.example.com")]
    [InlineData("https://example.com/notes")]
    [InlineData("https://example.com/?a=b")]
    [InlineData("https://user@example.com")]
    public void PublicUrl_Invalid(string? url)
    {
        Assert.Throws<InvalidOperationException>(() => new McpConfig
        {
            Enabled   = true,
            PublicUrl = url
        }.Validate());

        // It doesn't matter while the feature is off
        new McpConfig { PublicUrl = url }.Validate();
    }

    [Theory]
    [InlineData("my app", "https://example.com/callback")]
    [InlineData("app", "/callback")]
    [InlineData("app", "https://example.com/callback#part")]
    [InlineData("app", null)]
    public void Client_Invalid(string id, string? redirectUri)
        => Assert.Throws<InvalidOperationException>(() => new McpConfig
        {
            Enabled   = true,
            PublicUrl = "https://notes.example.com",
            Clients = new()
            {
                [id] = new()
                {
                    RedirectUris = redirectUri is null
                                       ? null
                                       : [redirectUri]
                }
            }
        }.Validate());

    [Fact]
    public void ConfiguredClient_ReplacesTheBuiltInOne()
    {
        var clients = new McpConfig { Clients = new() { ["chatgpt"] = new() { RedirectUris = ["https://example.com/callback"] } } }.GetClients();

        Assert.Equal(["claude", "claude-code", "chatgpt"], clients.Select(c => c.Id));
        var replaced = clients.Single(c => c.Id == "chatgpt");
        Assert.Equal("ChatGPT", replaced.Name);
        Assert.Equal(["https://example.com/callback"], replaced.RedirectUris);
    }
    #endregion

    private static object NewConnection(ConnectionPermissionsData? permissions = null)
        => new
        {
            name        = "Script",
            permissions = permissions ?? Permissions()
        };
}
