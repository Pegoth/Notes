using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Account.Sub;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     Erasing a lost device: it is logged out at once, told to delete its notes the next time it is online, and confirms it.
/// </summary>
public class LostDeviceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     An app with a widget session that is waiting to be erased, and the browser that asked for it.
    /// </summary>
    private static async Task<(HttpClient Browser, HttpClient App, HttpClient Widget, uint AppSessionId)> EraseApp(NotesApiFactory factory)
    {
        var browser = factory.CreateApiClient();
        await browser.LoginAsAdmin();

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var app = factory.CreateApiClient();
        var (me, _) = await app.Login("admin", "admin", SessionKind.App, "Pixel 7");
        var device = await (await app.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel 7" })).ReadJson<DeviceSessionCreateResponse>();
        var widget = factory.CreateApiClient(false, false);
        widget.DefaultRequestHeaders.Authorization = new("Device", device.Token);

        // Both are cached as valid now
        Assert.Equal(HttpStatusCode.OK, (await app.Get("/api/Auth/Me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await widget.Get("/api/Widget")).StatusCode);

        // Answered, so that only the erase leaves a notice
        await browser.PostJson($"/api/Account/Notices/{(await browser.Pull(0)).Notices.Single().Id}/Seen");

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.NoContent, (await browser.Delete($"/api/Account/Sessions/{me.SessionId}?erase=true")).StatusCode);

        return (browser, app, widget, me.SessionId);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("two-factor")]
    [InlineData("everywhere")]
    [InlineData("admin")]
    public async Task BulkLogouts_KeepTheWait(string how)
    {
        await using var factory = new NotesApiFactory();
        var (browser, app, widget, _) = await EraseApp(factory);
        var other = factory.CreateApiClient();
        await other.LoginAsAdmin();

        switch (how)
        {
            case "password":
                await browser.PutJson("/api/Account/Password",
                                      new
                                      {
                                          currentPassword = "admin",
                                          newPassword     = "a-new-password"
                                      });

                break;
            case "two-factor":
                await browser.EnableTwoFactor(factory, true);
                break;
            case "everywhere":
                await browser.PostJson("/api/Account/LogoutEverywhere");
                break;
            case "admin":
                await browser.CreateUser("bob", "bob-password");
                await using (var db = factory.CreateDbContext())
                {
                    // Another admin resets the password
                    await db.Users.Where(u => u.UserName == "bob").ExecuteUpdateAsync(s => s.SetProperty(u => u.IsAdmin, true), Ct);
                }

                var bob = factory.CreateApiClient();
                await bob.Login("bob", "bob-password");
                Assert.Equal(HttpStatusCode.NoContent, (await bob.PutJson("/api/Admin/Users/1/Password", new { newPassword = "a-new-password" })).StatusCode);
                break;
        }

        await (await other.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await app.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);
        await (await widget.Get("/api/Widget")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirm_RemovesTheSessionsAndTellsTheOthersOnce(bool widgetFirst)
    {
        await using var factory = new NotesApiFactory();
        var (browser, app, widget, _) = await EraseApp(factory);

        var response = await (widgetFirst
                                  ? widget
                                  : app).PostJson("/api/Auth/Erased");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        // The other one may confirm it too
        Assert.Equal(HttpStatusCode.NoContent,
                     (await (widgetFirst
                                 ? app
                                 : widget).PostJson("/api/Auth/Erased")).StatusCode);

        Assert.True(Assert.Single(await browser.GetJson<SessionData[]>("/api/Account/Sessions")).IsCurrent);
        await (await widget.Get("/api/Widget")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);

        var notice = Assert.Single((await browser.Pull(0)).Notices);
        Assert.Equal(NoticeKind.DeviceErased, notice.Kind);
        Assert.Equal("Pixel 7", notice.DeviceName);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, notice.At);
    }

    [Fact]
    public async Task Confirm_ByCookie_MakesTheBrowserANewDevice()
    {
        await using var factory = new NotesApiFactory();
        var (_, app, _, _) = await EraseApp(factory);

        var response = await app.PostJson("/api/Auth/Erased");
        var cookies  = response.Headers.GetValues("Set-Cookie").ToList();

        Assert.Contains(cookies, c => c.StartsWith($"{NotesApiFactory.CookieName}=;", StringComparison.Ordinal));
        Assert.Contains(cookies, c => c.StartsWith($"{NotesApiFactory.CookieName}_device_1=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Confirm_WithoutAWait_ChangesNothing()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostJson("/api/Auth/Erased")).StatusCode);

        await client.LoginAsAdmin();
        var response = await client.PostJson("/api/Auth/Erased");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Auth/Me")).StatusCode);
        Assert.Empty((await client.Pull(0)).Notices);
    }

    [Fact]
    public async Task Erase_LogsOutAtOnceAndTellsTheDevice()
    {
        await using var factory = new NotesApiFactory();
        var (browser, app, widget, appSessionId) = await EraseApp(factory);

        foreach (var request in new[] { app.Get("/api/Auth/Me"), app.Get("/api/Sync"), app.PushRaw(notes: [Changes.Note(Guid.CreateVersion7())]) })
        {
            var response = await request;
            await response.AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);

            // It needs the cookie to confirm
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        await (await widget.Get("/api/Widget")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);

        var sessions = await browser.GetJson<SessionData[]>("/api/Account/Sessions");
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, sessions.Single(s => s.Id == appSessionId).EraseRequestedAt);
        Assert.Null(sessions.Single(s => s.IsCurrent).EraseRequestedAt);

        await using var db = factory.CreateDbContext();
        Assert.Empty(db.Notes);
    }

    [Fact]
    public async Task Erase_NeedsALoginSessionOfTheUserOnAnotherDevice()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var (me, _) = await admin.LoginAsAdmin(SessionKind.App);
        var device = await (await admin.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();
        await admin.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        var (bobsMe, _) = await bob.Login("bob", "bob-password");

        await (await admin.Delete($"/api/Account/Sessions/{me.SessionId}?erase=true")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        foreach (var id in new[] { bobsMe.SessionId, device.SessionId, 999u })
            await (await admin.Delete($"/api/Account/Sessions/{id}?erase=true")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        Assert.Equal(HttpStatusCode.OK, (await bob.Get("/api/Auth/Me")).StatusCode);
    }

    [Fact]
    public async Task Wait_EndsWithAPlainLogout()
    {
        await using var factory = new NotesApiFactory();
        var (browser, app, widget, appSessionId) = await EraseApp(factory);

        Assert.Equal(HttpStatusCode.NoContent, (await browser.Delete($"/api/Account/Sessions/{appSessionId}")).StatusCode);

        await (await app.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await widget.Get("/api/Widget")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        Assert.Empty((await browser.Pull(0)).Notices);
    }

    [Fact]
    public async Task Wait_LastsAYear()
    {
        await using var factory = new NotesApiFactory();
        var (_, app, widget, _) = await EraseApp(factory);
        var maintenance = factory.Services.GetRequiredService<IMaintenanceService>();

        // The session itself would have expired long ago
        factory.Clock.Advance(TimeSpan.FromDays(364));
        await maintenance.Run(Ct);
        await (await app.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);
        await (await widget.Get("/api/Widget")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);

        factory.Clock.Advance(TimeSpan.FromDays(2));
        await maintenance.Run(Ct);
        await (await app.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }
}