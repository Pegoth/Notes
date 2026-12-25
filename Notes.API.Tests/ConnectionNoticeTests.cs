using System.Net;
using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Services;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;
using static Notes.API.Tests.Infrastructure.ConnectorExtensions;

namespace Notes.API.Tests;

/// <summary>
///     The AI apps and access tokens that a device added: they go when it is logged out as a stranger's or lost, and the other devices get a notice about them.
/// </summary>
public class ConnectionNoticeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A login of the admin on a new device, 10 seconds later: connecting needs a password from the last minute here.
    /// </summary>
    private static async Task<(HttpClient Client, uint SessionId)> LoginLater(NotesApiFactory factory, string? deviceName = null)
    {
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var client = factory.CreateApiClient();
        var (me, _) = await client.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, deviceName: deviceName);
        return (client, me.SessionId);
    }

    private static async Task<NoticeData[]> GetNotices(HttpClient client)
        => (await client.Pull(0)).Notices.Where(n => n.Kind is NoticeKind.ConnectionAdded).ToArray();

    private static async Task Answer(HttpClient client, uint id, string answer, HttpStatusCode expected = HttpStatusCode.NoContent)
        => Assert.Equal(expected, (await client.PostJson($"/api/Account/Notices/{id}/{answer}")).StatusCode);

    /// <summary>
    ///     Says that the only new login wasn't the user's.
    /// </summary>
    private static async Task LogOutStranger(HttpClient owner)
        => await Answer(owner, (await owner.Pull(0)).Notices.Single(n => n.Kind is NoticeKind.NewLogin).Id, "LogOut");

    private static async Task<string[]> GetConnectionNames(HttpClient client)
        => (await client.GetConnections()).Connections.Select(c => c.Name).Order(StringComparer.Ordinal).ToArray();

    /// <summary>
    ///     Calls the MCP endpoint without a message, which only a valid token gets past.
    /// </summary>
    private static async Task<bool> Works(NotesApiFactory factory, string token)
    {
        var ai = factory.CreateApiClient(false, false);
        ai.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return (await ai.PostJson("/mcp")).StatusCode is not HttpStatusCode.Unauthorized;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ApprovalUnderWay_IsRefused(bool isLost)
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)            = await LoginLater(factory);
        var (stranger, sessionId) = await LoginLater(factory);
        var ticket = await stranger.Approve();

        // Behind the back of the session cache, as if the device was logged out after its request had passed the authentication
        await using (var db = factory.CreateDbContext())
        {
            var session = db.Sessions.Where(s => s.Id == sessionId);
            if (isLost)
                await session.ExecuteUpdateAsync(s => s.SetProperty(x => x.EraseRequestedAt, factory.Clock.GetUtcNow().UtcDateTime), Ct);
            else
                await session.ExecuteDeleteAsync(Ct);
        }

        Assert.Equal("true", (await stranger.Get(AuthorizeUrl(changes: ("ticket", ticket)))).ReadRedirect("/connect")["expired"]);
        await (await stranger.PostJson("/api/Connections/Token",
                                       new
                                       {
                                           name        = "Script",
                                           permissions = Permissions()
                                       })).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);

        Assert.Empty(await GetConnectionNames(owner));
        Assert.Empty(await GetNotices(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoggingOutAStrangersOrLostDevice_DisconnectsWhatItConnected(bool isLost)
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await LoginLater(factory);
        var myApp   = await owner.Connect(name: "Mine");
        var myToken = (await owner.CreateAccessToken(name: "My script")).Token;

        var (stranger, sessionId) = await LoginLater(factory);
        var app   = await stranger.Connect(name: "Theirs");
        var token = (await stranger.CreateAccessToken(name: "Their script")).Token;
        var code  = await stranger.GetCode(name: "Not signed in yet");
        foreach (var valid in new[] { myApp.AccessToken, myToken, app.AccessToken, token })
            Assert.True(await Works(factory, valid));

        if (isLost)
            Assert.Equal(HttpStatusCode.NoContent, (await owner.Delete($"/api/Account/Sessions/{sessionId}?erase=true")).StatusCode);
        else
            await LogOutStranger(owner);

        Assert.False(await Works(factory, app.AccessToken));
        Assert.False(await Works(factory, token));
        await (await stranger.RefreshRaw(app.RefreshToken)).AssertOAuthError("invalid_grant");
        await (await stranger.ExchangeRaw(code)).AssertOAuthError("invalid_grant");
        Assert.Empty(await GetNotices(owner));

        Assert.True(await Works(factory, myApp.AccessToken));
        Assert.True(await Works(factory, myToken));
        Assert.NotEmpty((await (await owner.RefreshRaw(myApp.RefreshToken)).ReadTokens()).AccessToken);
        Assert.Equal(["Mine", "My script"], await GetConnectionNames(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoggingOutADevice_KeepsConnectionsFromBeforeTheirDeviceWasStored(bool isLost)
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)            = await LoginLater(factory);
        var (stranger, sessionId) = await LoginLater(factory);
        var token = (await stranger.CreateAccessToken()).Token;
        await using (var db = factory.CreateDbContext())
        {
            await db.Sessions
                    .Where(s => s.Kind == SessionKind.Connector)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.DeviceKnownSince, (DateTime?) null), Ct);
        }

        if (isLost)
            await owner.Delete($"/api/Account/Sessions/{sessionId}?erase=true");
        else
            await LogOutStranger(owner);

        Assert.True(await Works(factory, token));
        Assert.Equal(["Script"], await GetConnectionNames(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Notice_IsShownOnTheOtherDevicesOnly_AndOlderOnesCloseIt(bool isToken)
    {
        await using var factory = new NotesApiFactory();
        var (older, _)  = await LoginLater(factory);
        var (client, _) = await LoginLater(factory, "Pixel 7");
        var (newer, _)  = await LoginLater(factory);

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        if (isToken)
            await client.CreateAccessToken(name: " My app ");
        else
            await client.Connect(name: " My app ");

        // The device that connected it can neither see nor answer it, also after logging in again
        Assert.Empty(await GetNotices(client));
        var notice = Assert.Single(await GetNotices(newer));
        Assert.Equal(("My app", "Pixel 7", factory.Clock.GetUtcNow().UtcDateTime, false), (notice.ConnectionName, notice.DeviceName, notice.At, notice.Read));
        await client.PostJson("/api/Auth/Logout");
        await client.LoginAsAdmin();
        Assert.Empty(await GetNotices(client));
        await Answer(client, notice.Id, "Seen", HttpStatusCode.NotFound);
        await Answer(client, notice.Id, "Disconnect", HttpStatusCode.NotFound);

        // A device that came after it can't answer for the others, or a stranger's second device could hide it
        await newer.PostJson("/api/Account/Notices/Read", new { ids = new[] { notice.Id } });
        await Answer(newer, notice.Id, "Seen");
        Assert.False(Assert.Single(await GetNotices(older)).Read);

        // It can disconnect the app, which it could in Settings too
        await Answer(newer, notice.Id, "Disconnect");
        Assert.Empty(await GetConnectionNames(older));
        Assert.Equal(notice.Id, Assert.Single(await GetNotices(older)).Id);

        await older.PostJson("/api/Account/Notices/Read", new { ids = new[] { notice.Id } });
        Assert.True(Assert.Single(await GetNotices(newer)).Read);
        await Answer(older, notice.Id, "Seen");
        Assert.Empty(await GetNotices(newer));
    }

    [Fact]
    public async Task Disconnect_EndsTheConnectionAndClosesTheNotice()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)  = await LoginLater(factory);
        var (second, _) = await LoginLater(factory);
        var login = (await owner.Pull(0)).Notices.Single();
        var app   = await second.Connect();
        var token = (await second.CreateAccessToken()).Token;

        // Each notice has its own answers
        var notice = (await GetNotices(owner)).Single(n => n.ConnectionName == "Claude");
        await Answer(owner, login.Id, "Disconnect", HttpStatusCode.NotFound);
        await Answer(owner, notice.Id, "LogOut", HttpStatusCode.NotFound);

        await Answer(owner, notice.Id, "Disconnect");
        Assert.False(await Works(factory, app.AccessToken));
        Assert.True(await Works(factory, token));
        Assert.Equal(["Script"], await GetConnectionNames(owner));
        Assert.Equal("Script", Assert.Single(await GetNotices(owner)).ConnectionName);

        // The device itself stays logged in
        Assert.Equal(HttpStatusCode.OK, (await second.Get("/api/Auth/Me")).StatusCode);
    }

    [Fact]
    public async Task Disconnect_IsOnlyForTheUsersOwn()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)  = await LoginLater(factory);
        var (second, _) = await LoginLater(factory);
        await second.CreateAccessToken();
        var id = Assert.Single(await GetNotices(owner)).Id;
        await owner.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");

        Assert.Empty((await bob.Pull(0)).Notices);
        await Answer(bob, id, "Disconnect", HttpStatusCode.NotFound);
        await Answer(bob, id, "Seen", HttpStatusCode.NotFound);
        Assert.Equal(["Script"], await GetConnectionNames(owner));
        Assert.Single(await GetNotices(owner));
    }

    [Fact]
    public async Task ManyNotices_DontHideTheLogin()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await LoginLater(factory);
        await LoginLater(factory);
        await using (var db = factory.CreateDbContext())
        {
            // Tokens are quickly made, so a stranger could make enough of them to push out the notice of their login
            var now = factory.Clock.GetUtcNow().UtcDateTime;
            db.Notices.AddRange(Enumerable.Range(1, NoticeService.MaxNotices + 1)
                                          .Select(i => new NoticeDbo
                                           {
                                               UserId    = 1,
                                               Kind      = NoticeKind.ConnectionAdded,
                                               CreatedAt = now,
                                               UpdatedAt = now.AddSeconds(i)
                                           }));

            await db.SaveChangesAsync(Ct);
        }

        var notices = (await owner.Pull(0)).Notices;
        Assert.Equal(NoticeService.MaxNotices + 1, notices.Length);
        Assert.Equal(NoticeKind.NewLogin, notices[^1].Kind);

        // The bell marks all of them at once
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostJson("/api/Account/Notices/Read", new { ids = notices.Select(n => n.Id) })).StatusCode);
        Assert.All((await owner.Pull(0)).Notices, n => Assert.True(n.Read));
    }

    [Fact]
    public async Task Notice_StaysWhenTheAppIsDisconnectedOrRenamed()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)    = await LoginLater(factory);
        var (stranger, _) = await LoginLater(factory);
        var id = (await stranger.CreateAccessToken()).Connection.Id;

        await stranger.PutJson($"/api/Connections/{id}",
                               new
                               {
                                   name        = "Harmless",
                                   permissions = Permissions()
                               });

        Assert.Equal(HttpStatusCode.NoContent, (await stranger.Delete($"/api/Connections/{id}")).StatusCode);

        var notice = Assert.Single(await GetNotices(owner));
        Assert.Equal("Script", notice.ConnectionName);

        // There is nothing left to disconnect, but the answer is the same
        await Answer(owner, notice.Id, "Disconnect");
        Assert.Empty(await GetNotices(owner));
    }

    [Fact]
    public async Task Pages_HearOfItAtOnce()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)  = await LoginLater(factory);
        var (second, _) = await LoginLater(factory);
        using var page     = await EventStream.Open(owner);
        var       revision = await page.Next();

        await second.CreateAccessToken();
        Assert.Equal(revision + 1, await page.Next());

        await second.Connect();
        Assert.Equal(revision + 2, await page.Next());
    }

    [Fact]
    public async Task Reconnecting_LeavesOneNotice_ButNotForAnotherDevice()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)  = await LoginLater(factory);
        var (second, _) = await LoginLater(factory);
        await second.Connect();
        var first = Assert.Single(await GetNotices(owner));

        // The notice is about the connection that works now
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        await second.Connect();
        var again = Assert.Single(await GetNotices(owner));
        Assert.True(again.At > first.At);

        // A stranger can't replace a notice about someone else
        var (stranger, _) = await LoginLater(factory);
        await stranger.Connect();
        Assert.Equal(2, (await GetNotices(owner)).Length);

        await Answer(owner, again.Id, "Disconnect");
        Assert.Equal(["Claude"], await GetConnectionNames(owner));
        await Answer(owner, Assert.Single(await GetNotices(owner)).Id, "Disconnect");
        Assert.Empty(await GetConnectionNames(owner));
    }

    [Fact]
    public async Task SessionsFromBeforeTheNotices_TakeTheirConnectionsAlongToo()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _)        = await LoginLater(factory);
        var (lost, sessionId) = await LoginLater(factory);
        await using (var db = factory.CreateDbContext())
        {
            await db.Sessions.ExecuteUpdateAsync(s => s.SetProperty(x => x.DeviceKnownSince, (DateTime?) null), Ct);
        }

        await owner.CreateAccessToken(name: "Mine");
        await lost.CreateAccessToken(name: "Theirs");
        Assert.Equal("Theirs", Assert.Single(await GetNotices(owner)).ConnectionName);
        Assert.Equal("Mine", Assert.Single(await GetNotices(lost)).ConnectionName);

        await owner.Delete($"/api/Account/Sessions/{sessionId}?erase=true");
        Assert.Equal(["Mine"], await GetConnectionNames(owner));
        Assert.Empty(await GetNotices(owner));
    }
}