using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Auth.Enums;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Account.Sub;
using Notes.API.Models.Responses.Auth;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class AccountTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ChangePassword_RevokesOtherSessionsButKeepsTheCurrentOneAndItsDeviceSession()
    {
        await using var factory  = new NotesApiFactory();
        var             app      = factory.CreateApiClient();
        var             browser  = factory.CreateApiClient();
        var             sessions = factory.Services.GetRequiredService<ISessionService>();
        await app.LoginAsAdmin(SessionKind.App);
        await browser.LoginAsAdmin();
        var device = await (await app.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();

        var response = await app.PutJson("/api/Account/Password",
                                         new
                                         {
                                             currentPassword = NotesApiFactory.AdminPassword,
                                             newPassword     = "new-password"
                                         });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.Get("/api/Auth/Me")).StatusCode);
        Assert.NotNull(await sessions.Validate(device.Token, SessionTokenType.Device, Ct));
        await (await browser.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);

        await (await browser.LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword)).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        await browser.Login(NotesApiFactory.AdminUserName, "new-password");
    }

    [Fact]
    public async Task ChangePassword_TooShort_Returns400InvalidRequest()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PutJson("/api/Account/Password",
                                            new
                                            {
                                                currentPassword = NotesApiFactory.AdminPassword,
                                                newPassword     = "short"
                                            });

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrentPassword_Returns400InvalidPassword()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PutJson("/api/Account/Password",
                                            new
                                            {
                                                currentPassword = "wrong",
                                                newPassword     = "new-password"
                                            });

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
    }

    [Fact]
    public async Task ChangeUserName_AppliesImmediatelyAndRejectsTakenNames()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await AdminTests.CreateUser(client, "bob", "bob-password");

        // Cache the session with the old name
        Assert.Equal(NotesApiFactory.AdminUserName, (await client.GetJson<MeResponse>("/api/Auth/Me")).UserName);

        var taken = await client.PutJson("/api/Account/UserName",
                                         new
                                         {
                                             newUserName = " BOB ",
                                             password    = NotesApiFactory.AdminPassword
                                         });

        await taken.AssertError(HttpStatusCode.Conflict, ErrorCodes.UserNameTaken);

        var renamed = await client.PutJson("/api/Account/UserName",
                                           new
                                           {
                                               newUserName = " Root ",
                                               password    = NotesApiFactory.AdminPassword
                                           });

        Assert.Equal(HttpStatusCode.NoContent, renamed.StatusCode);
        Assert.Equal("Root", (await client.GetJson<MeResponse>("/api/Auth/Me")).UserName);

        await factory.CreateApiClient().Login("root", NotesApiFactory.AdminPassword);
    }

    [Fact]
    public async Task DeviceSession_FromWebSession_Returns403()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" });

        await response.AssertError(HttpStatusCode.Forbidden, ErrorCodes.AppSessionRequired);
    }

    [Fact]
    public async Task DeviceSession_IsRevokedWithItsAppSession()
    {
        await using var factory  = new NotesApiFactory();
        var             client   = factory.CreateApiClient();
        var             sessions = factory.Services.GetRequiredService<ISessionService>();
        var (me, _) = await client.LoginAsAdmin(SessionKind.App);

        var response = await client.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var device = await response.ReadJson<DeviceSessionCreateResponse>();

        // Valid only through the Device scheme
        var validated = await sessions.Validate(device.Token, SessionTokenType.Device, Ct);
        Assert.NotNull(validated);
        Assert.Equal(SessionKind.Device, validated.Session.Kind);
        Assert.Null(await sessions.Validate(device.Token, SessionTokenType.Cookie, Ct));
        Assert.Null(await sessions.Validate(device.Token, SessionTokenType.Connector, Ct));
        await (await factory.CreateClientWithToken(device.Token).Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);

        var listed = await client.GetJson<SessionData[]>("/api/Account/Sessions");
        Assert.Contains(listed, s => s.Id == device.SessionId && s.ParentSessionId == me.SessionId && s.DeviceName == "Pixel");

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJson("/api/Auth/Logout")).StatusCode);

        Assert.Null(await sessions.Validate(device.Token, SessionTokenType.Device, Ct));
        await using var db = factory.CreateDbContext();
        Assert.False(db.Sessions.Any(s => s.Id == device.SessionId));
    }

    [Fact]
    public async Task DeviceSession_ReplacesThePreviousOne()
    {
        await using var factory  = new NotesApiFactory();
        var             client   = factory.CreateApiClient();
        var             sessions = factory.Services.GetRequiredService<ISessionService>();
        await client.LoginAsAdmin(SessionKind.App);

        var first  = await (await client.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();
        var second = await (await client.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();

        Assert.Null(await sessions.Validate(first.Token, SessionTokenType.Device, Ct));
        Assert.NotNull(await sessions.Validate(second.Token, SessionTokenType.Device, Ct));
    }

    [Fact]
    public async Task LogoutEverywhere_RevokesEverySession()
    {
        await using var factory = new NotesApiFactory();
        var             first   = factory.CreateApiClient();
        var             second  = factory.CreateApiClient();
        await first.LoginAsAdmin();
        await second.LoginAsAdmin();

        Assert.Equal(HttpStatusCode.NoContent, (await first.PostJson("/api/Account/LogoutEverywhere")).StatusCode);

        await (await first.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await second.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task RevokeSession_Current_ClearsTheCookie()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, _) = await client.LoginAsAdmin();

        var response = await client.Delete($"/api/Account/Sessions/{me.SessionId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", response.GetSessionSetCookie(), StringComparison.OrdinalIgnoreCase);
        await (await client.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task RevokeSession_IsImmediate()
    {
        await using var factory = new NotesApiFactory();
        var             first   = factory.CreateApiClient();
        var             second  = factory.CreateApiClient();
        await first.LoginAsAdmin();
        var (secondMe, _) = await second.LoginAsAdmin();

        // Cache the second session
        Assert.Equal(HttpStatusCode.OK, (await second.Get("/api/Auth/Me")).StatusCode);

        var sessions = await first.GetJson<SessionData[]>("/api/Account/Sessions");
        Assert.Equal(2, sessions.Length);
        Assert.Single(sessions, s => s.IsCurrent);
        Assert.Contains(sessions, s => s.Id == secondMe.SessionId && !s.IsCurrent);

        var revoke = await first.Delete($"/api/Account/Sessions/{secondMe.SessionId}");
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Null(revoke.GetSessionSetCookie());

        await (await second.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        Assert.Equal(HttpStatusCode.OK, (await first.Get("/api/Auth/Me")).StatusCode);
    }

    [Fact]
    public async Task RevokeSession_OfAnotherUser_Returns404()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await AdminTests.CreateUser(admin, "bob", "bob-password");

        var bob = factory.CreateApiClient();
        var (bobMe, _) = await bob.Login("bob", "bob-password");

        await (await admin.Delete($"/api/Account/Sessions/{bobMe.SessionId}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.OK, (await bob.Get("/api/Auth/Me")).StatusCode);
    }
}