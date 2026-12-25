using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Services;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Constants;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     The notices about logins on new devices: who sees them, and that whoever got in can't hide them.
/// </summary>
public class NoticeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A login of the admin 10 seconds later. The client keeps its cookies, so its next login is one from the same device.
    /// </summary>
    private static async Task<HttpClient> LoginLater(NotesApiFactory factory, HttpClient? client = null, string? deviceName = null)
    {
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        client ??= factory.CreateApiClient();
        await client.Login("admin", "admin", deviceName: deviceName);
        return client;
    }

    private static async Task<NoticeData[]> GetNotices(HttpClient client)
        => (await client.Pull(0)).Notices;

    private static async Task Answer(HttpClient client, uint id, string answer, HttpStatusCode expected = HttpStatusCode.NoContent)
        => Assert.Equal(expected, (await client.PostJson($"/api/Account/Notices/{id}/{answer}")).StatusCode);

    private static async Task MarkAsRead(HttpClient client, params uint[] ids)
        => Assert.Equal(HttpStatusCode.NoContent, (await client.PostJson("/api/Account/Notices/Read", new { ids })).StatusCode);

    [Fact]
    public async Task Cookie_From1_14_1_IsAKnownDevice()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);

        await using var db     = factory.CreateDbContext();
        var             key    = Convert.FromBase64String((await db.GetStateValue<string>(StateKeys.KnownDeviceKey, null, Ct))!);
        var             client = factory.CreateApiClient(false);
        client.DefaultRequestHeaders.Add("Cookie", $"{NotesApiFactory.CookieName}_device_1={WebEncoders.Base64UrlEncode(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("known-device:1")))}");
        await LoginLater(factory, client);

        Assert.Empty(await GetNotices(owner));
    }

    [Fact]
    public async Task FirstLogin_AfterANotice_LeavesNone()
    {
        await using var factory = new NotesApiFactory();
        await using (var db = factory.CreateDbContext())
        {
            // A notice from someone else raises the revision, which doesn't mean that the account was used
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.SyncRevision, 1), Ct);
        }

        Assert.Empty(await GetNotices(await LoginLater(factory)));
    }

    [Fact]
    public async Task FirstLogin_LeavesNone()
    {
        await using var factory = new NotesApiFactory();
        await LoginLater(factory);

        await using var db = factory.CreateDbContext();
        Assert.Empty(db.Notices);
    }

    [Fact]
    public async Task LogOut_EndsEverySessionOfTheDevice_AndItsNextLoginIsNoticedAgain()
    {
        await using var factory  = new NotesApiFactory();
        var             owner    = await LoginLater(factory);
        var             stranger = await LoginLater(factory);

        // Logged in twice: the first session's cookie was only replaced
        var (_, first) = await stranger.Login("admin", "admin");
        await LoginLater(factory, stranger, "Second");
        var notice = Assert.Single(await GetNotices(owner));
        Assert.Equal("Second", notice.DeviceName);

        await Answer(owner, notice.Id, "LogOut");

        await (await stranger.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await factory.CreateClientWithToken(first).Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        Assert.Equal(HttpStatusCode.OK, (await owner.Get("/api/Auth/Me")).StatusCode);
        Assert.Empty(await GetNotices(owner));

        // The password is still the same, and the device has a cookie by now
        await LoginLater(factory, stranger, "Third");
        Assert.Equal("Third", Assert.Single(await GetNotices(owner)).DeviceName);
        Assert.Empty(await GetNotices(stranger));
    }

    [Fact]
    public async Task LogOut_KeepsADeviceWaitingToBeErased()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        var             lost    = factory.CreateApiClient();
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var (me, _) = await lost.LoginAsAdmin();
        await owner.Delete($"/api/Account/Sessions/{me.SessionId}?erase=true");

        await Answer(owner, Assert.Single(await GetNotices(owner)).Id, "LogOut");

        await (await lost.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.DeviceErased);
    }

    [Fact]
    public async Task Login_AfterEverySessionEnded_IsNoticed()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        await owner.Push([Changes.Group(Guid.CreateVersion7(), "Work")]);
        await owner.PostJson("/api/Auth/LogoutEverywhere");

        await LoginLater(factory);

        await LoginLater(factory, owner);
        Assert.Single(await GetNotices(owner));
    }

    [Fact]
    public async Task Maintenance_DeletesOldOnes()
    {
        await using var factory     = new NotesApiFactory();
        var             maintenance = factory.Services.GetRequiredService<IMaintenanceService>();
        await using (var db = factory.CreateDbContext())
        {
            var now = factory.Clock.GetUtcNow().UtcDateTime;
            foreach (var (name, kind, days, rejected) in new[] { ("a", NoticeKind.DeviceErased, 91, false), ("b", NoticeKind.DeviceErased, 89, false), ("c", NoticeKind.NewLogin, 364, true), ("d", NoticeKind.NewLogin, 366, false) })
                db.Notices.Add(new()
                {
                    UserId     = 1,
                    Kind       = kind,
                    DeviceName = name,
                    CreatedAt  = now.AddDays(-days),
                    UpdatedAt  = now.AddDays(-days),
                    RejectedAt = rejected
                                     ? now
                                     : null
                });

            await db.SaveChangesAsync(Ct);
        }

        await maintenance.Run(Ct);

        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(["b", "c"], db.Notices.OrderBy(n => n.DeviceName).Select(n => n.DeviceName));
        }
    }

    [Fact]
    public async Task NewDevice_IsNoticedOnTheOthersOnly()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        var             second  = await LoginLater(factory, deviceName: "Pixel 7");

        var notice = Assert.Single(await GetNotices(owner));
        Assert.Equal(NoticeKind.NewLogin, notice.Kind);
        Assert.Equal("Pixel 7", notice.DeviceName);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, notice.At);
        Assert.Empty(await GetNotices(second));

        // Also with a cursor that has nothing new
        Assert.Single((await owner.Pull((await owner.Pull(0)).Cursor)).Notices);
    }

    [Fact]
    public async Task NewDevice_NeedsTheCodeBeforeItIsNoticed()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        await owner.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        var stranger = factory.CreateApiClient();
        await (await stranger.LoginAsAdminWithCode(null)).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
        Assert.Empty(await GetNotices(owner));

        Assert.Equal(HttpStatusCode.OK, (await stranger.LoginAsAdminWithCode(factory.GetTwoFactorCode())).StatusCode);
        Assert.Single(await GetNotices(owner));
    }

    [Fact]
    public async Task OtherUsers_HaveTheirOwn()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        await LoginLater(factory);
        await owner.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");
        var notice = Assert.Single(await GetNotices(owner));

        Assert.Empty(await GetNotices(bob));
        await Answer(bob, notice.Id, "Seen", HttpStatusCode.NotFound);
        await Answer(bob, notice.Id, "LogOut", HttpStatusCode.NotFound);
        Assert.Single(await GetNotices(owner));
    }

    [Fact]
    public async Task Pages_HearOfThemAtOnce()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        using var       page    = await EventStream.Open(owner);
        Assert.Equal(0, await page.Next());

        await LoginLater(factory);
        Assert.Equal(1, await page.Next());
        var pull = await owner.Pull(0);
        Assert.Equal(1, pull.Cursor);
        var id = Assert.Single(pull.Notices).Id;

        await MarkAsRead(owner, id);
        Assert.Equal(2, await page.Next());

        // Nothing changes the second time
        await MarkAsRead(owner, id);
        Assert.True(await page.IsSilent());

        await Answer(owner, id, "Seen");
        Assert.Equal(3, await page.Next());
    }

    [Fact]
    public async Task Read_MarksThemOnEveryDevice_UntilTheDeviceLogsInAgain()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        var             second  = await LoginLater(factory);
        await Answer(owner, Assert.Single(await GetNotices(owner)).Id, "Seen");
        var third = await LoginLater(factory);
        await LoginLater(factory);

        // Newest first
        var notices = await GetNotices(owner);
        Assert.Equal(2, notices.Length);
        Assert.True(notices[0].At > notices[1].At);
        Assert.All(notices, n => Assert.False(n.Read));

        // Unknown ones don't matter: another device may have dismissed them
        await MarkAsRead(owner, notices[1].Id, 999);
        Assert.Equal([false, true], (await GetNotices(second)).Select(n => n.Read));

        await MarkAsRead(owner, [.. notices.Select(n => n.Id)]);
        Assert.All(await GetNotices(second), n => Assert.True(n.Read));

        await LoginLater(factory, third);
        Assert.Equal([false, true], (await GetNotices(owner)).Select(n => n.Read));
    }

    [Fact]
    public async Task Read_TakesOnlyAsManyAsAreShown()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);

        await MarkAsRead(owner, [.. Enumerable.Range(1, NoticeService.MaxNotices * NoticeService.Sorts).Select(i => (uint) i)]);
        await (await owner.PostJson("/api/Account/Notices/Read", new { ids = Enumerable.Range(1, NoticeService.MaxNotices * NoticeService.Sorts + 1) }))
           .AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Seen_ClosesItEverywhere_AndTheDeviceIsKnown()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        var             second  = await LoginLater(factory);

        await Answer(owner, Assert.Single(await GetNotices(owner)).Id, "Seen");
        Assert.Empty(await GetNotices(owner));

        await second.PostJson("/api/Auth/Logout");
        await LoginLater(factory, second);
        Assert.Empty(await GetNotices(owner));
        Assert.Equal(HttpStatusCode.OK, (await second.Get("/api/Auth/Me")).StatusCode);
    }

    [Fact]
    public async Task SessionsFromBeforeTheNotices_SeeAndAnswerThem()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginLater(factory);
        await using (var db = factory.CreateDbContext())
        {
            await db.Sessions.ExecuteUpdateAsync(s => s.SetProperty(x => x.DeviceKnownSince, (DateTime?) null), Ct);
        }

        await LoginLater(factory);
        await Answer(owner, Assert.Single(await GetNotices(owner)).Id, "Seen");
        Assert.Empty(await GetNotices(owner));

        // Its cookie is as old as the session when it is renewed, so the next login still counts as the user's
        factory.Clock.Advance(TimeSpan.FromHours(2));
        await owner.Get("/api/Auth/Me");
        await LoginLater(factory, owner);
        await LoginLater(factory);
        await Answer(owner, Assert.Single(await GetNotices(owner)).Id, "Seen");
        Assert.Empty(await GetNotices(owner));
    }

    [Fact]
    public async Task Stranger_CantHideIt()
    {
        await using var factory  = new NotesApiFactory();
        var             owner    = await LoginLater(factory);
        var             stranger = await LoginLater(factory);
        var             id       = Assert.Single(await GetNotices(owner)).Id;

        await Answer(stranger, id, "Seen", HttpStatusCode.NotFound);
        await Answer(stranger, id, "LogOut", HttpStatusCode.NotFound);

        // Nor after logging in again, on the same device or without its cookies
        await stranger.PostJson("/api/Auth/Logout");
        await LoginLater(factory, stranger);
        Assert.Empty(await GetNotices(stranger));
        await Answer(stranger, id, "Seen", HttpStatusCode.NotFound);

        var another = await LoginLater(factory);
        Assert.Equal(id, Assert.Single(await GetNotices(another)).Id);
        await Answer(stranger, Assert.Single(await GetNotices(stranger)).Id, "Seen");
        await MarkAsRead(stranger, id);
        await MarkAsRead(another, id);
        Assert.False(Assert.Single(await GetNotices(another)).Read);
        await Answer(another, id, "Seen");
        await Answer(another, id, "LogOut");

        var notice = Assert.Single(await GetNotices(owner));
        Assert.Equal(id, notice.Id);
        Assert.False(notice.Read);
    }
}