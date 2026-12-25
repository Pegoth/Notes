using System.Net;
using System.Net.Mime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Notes.API.Controllers;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Responses.Account;
using Notes.API.Services;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     The connection that tells the open pages of a user about changes, and the pause before a page sends its own.
/// </summary>
public class SyncEventTests
{
    [Theory]
    [InlineData("logout")]
    [InlineData("session")]
    [InlineData("erase")]
    [InlineData("password")]
    [InlineData("reset")]
    [InlineData("delete")]
    [InlineData("expired")]
    public async Task Events_EndWithTheSession(string how)
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             client  = factory.CreateApiClient();
        var             other   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("bob", "bob-password");
        var (me, _) = await client.Login("bob", "bob-password");
        await other.Login("bob", "bob-password");

        // The notice of the second login made it 1
        using var page = await EventStream.Open(client);
        Assert.Equal(1, await page.Next());

        var response = how switch
        {
            "logout"  => await client.PostJson("/api/Auth/Logout"),
            "session" => await other.Delete($"/api/Account/Sessions/{me.SessionId}"),
            "erase"   => await other.Delete($"/api/Account/Sessions/{me.SessionId}?erase=true"),
            "password" => await other.PutJson("/api/Account/Password",
                                              new
                                              {
                                                  currentPassword = "bob-password",
                                                  newPassword     = "a-new-password"
                                              }),
            "reset"  => await admin.PutJson($"/api/Admin/Users/{me.UserId}/Password", new { newPassword = "a-new-password" }),
            "delete" => await admin.Delete($"/api/Admin/Users/{me.UserId}"),
            _        => null
        };

        if (response is null)
        {
            // Nobody ends an expired session, so the page only learns it the next time it is woken
            factory.Clock.Advance(TimeSpan.FromDays(31));
            factory.Services.GetRequiredService<ISyncNotifier>().NotifyAll();
        }
        else
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        Assert.Null(await page.Next());
    }

    [Theory]
    [InlineData(null, 1500)]
    [InlineData("250", 250)]
    public async Task Pull_TellsThePauseBeforeSending(string? setting, int expected)
    {
        await using var factory = new NotesApiFactory(settings: setting is null
                                                                    ? null
                                                                    : new Dictionary<string, string> { ["Sync:SendAfterMilliseconds"] = setting });

        var client = factory.CreateApiClient();
        await client.LoginAsAdmin();

        Assert.Equal(expected, (await client.Pull(0)).SendAfterMilliseconds);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(250, true)]
    [InlineData(60_000, true)]
    [InlineData(249, false)]
    [InlineData(60_001, false)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void SendAfterMilliseconds_IsValidated(int? sendAfter, bool valid)
    {
        var config = new SyncConfig { SendAfterMilliseconds = sendAfter };
        if (valid)
            config.Validate();
        else
            Assert.Throws<InvalidOperationException>(config.Validate);
    }

    [Fact]
    public async Task Events_End_WhenTheServerStops()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        using var page = await EventStream.Open(client);
        Assert.Equal(0, await page.Next());

        factory.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();

        Assert.Null(await page.Next());
    }

    [Fact]
    public async Task Events_GoOn_InTheSessionThatIsKept()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        using var page = await EventStream.Open(client);
        Assert.Equal(0, await page.Next());

        await client.PutJson("/api/Account/Password",
                             new
                             {
                                 currentPassword = "admin",
                                 newPassword     = "a-new-password"
                             });

        // Woken to check its session
        Assert.Equal(0, await page.Next());

        await client.Push(notes: [Changes.Note(Guid.CreateVersion7())]);
        Assert.Equal(1, await page.Next());
    }

    [Fact]
    public async Task Events_NeedAWebOrAppSession()
    {
        await using var factory = new NotesApiFactory();
        var             app     = factory.CreateApiClient();
        await app.LoginAsAdmin(SessionKind.App);
        var device     = await (await app.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();
        var connection = await app.CreateAccessToken();

        await (await factory.CreateApiClient().Get(SyncController.EventsPath)).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);

        foreach (var (scheme, token) in new[] { ("Device", device.Token), ("Bearer", connection.Token) })
        {
            var client = factory.CreateApiClient(false);
            client.DefaultRequestHeaders.Authorization = new(scheme, token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.Get(SyncController.EventsPath)).StatusCode);
        }
    }

    [Fact]
    public async Task Events_SayNothing_WhenNothingOfTheUserChanged()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             bob     = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.CreateUser("bob", "bob-password");
        await bob.Login("bob", "bob-password");
        await client.Push(notes: [Changes.Note(id)]);

        using var page = await EventStream.Open(client);
        Assert.Equal(1, await page.Next());

        // The same again, a conflict, a refused change, and one of another user
        await client.Push(notes: [Changes.Note(id, 1)]);
        await client.Push(notes: [Changes.Note(id, 7, "Conflict")]);
        await client.Push(notes: [Changes.Note(id, 1, "Refused", sortKey: "!")]);
        await bob.Push(notes: [Changes.Note(Guid.CreateVersion7())]);

        Assert.True(await page.IsSilent());

        await client.Push(notes: [Changes.Note(id, 1, "Changed")]);
        Assert.Equal(2, await page.Next());
    }

    [Fact]
    public async Task Events_TellTheRevision_AtOnceAndAfterEveryChange()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             other   = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await other.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(Guid.CreateVersion7())]);

        using var page = await EventStream.Open(client);
        Assert.Equal(MediaTypeNames.Text.EventStream, page.Response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["no"], page.Response.Headers.GetValues("X-Accel-Buffering"));
        Assert.True(page.Response.Headers.CacheControl?.NoStore);
        Assert.Equal(2, await page.Next());

        await other.Push([Changes.Group(Guid.CreateVersion7(), "Group")]);
        Assert.Equal(3, await page.Next());

        await other.Push(dashboards: [Changes.Dashboard(Guid.CreateVersion7())]);
        Assert.Equal(4, await page.Next());

        // Its own changes too, which it recognizes by its cursor
        await client.Push(notes: [Changes.Note(Guid.CreateVersion7())]);
        Assert.Equal(5, await page.Next());

        // One page that leaves doesn't end the others
        using (var second = await EventStream.Open(other))
        {
            Assert.Equal(5, await second.Next());
        }

        await other.Push(notes: [Changes.Note(Guid.CreateVersion7())]);
        Assert.Equal(6, await page.Next());
    }

    [Fact]
    public async Task Events_TellWhatAnAiAppChanged()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await using var ai = await McpSession.Connect(factory, client);

        // Connecting it was a revision of its own, for the notice
        using var page = await EventStream.Open(client);
        Assert.Equal(1, await page.Next());

        Assert.False((await ai.CallRaw("create_note",
                                       new
                                       {
                                           title = "From the AI",
                                           text  = "Text"
                                       })).IsError is true);

        Assert.Equal(2, await page.Next());
    }

    [Fact]
    public async Task Events_TooManyOfOneUser_Return429()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, _) = await client.LoginAsAdmin();
        var notifier  = factory.Services.GetRequiredService<ISyncNotifier>();
        var listeners = Enumerable.Range(0, SyncNotifier.MaxListenersPerUser).Select(_ => notifier.Listen(me.UserId)!).ToList();
        Assert.All(listeners, Assert.NotNull);

        await (await client.Get(SyncController.EventsPath)).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
        Assert.NotNull(notifier.Listen(me.UserId + 1));

        // One that ends makes room for another, and ending it twice for no more than that
        listeners[0].Dispose();
        listeners[0].Dispose();
        using var page = await EventStream.Open(client);
        Assert.Equal(0, await page.Next());
        Assert.Null(notifier.Listen(me.UserId));
    }

    [Fact]
    public async Task Listener_IsWokenOnce_ForSignalsBetweenTwoWaits()
    {
        var       notifier = new SyncNotifier();
        using var listener = notifier.Listen(1)!;
        using var other    = notifier.Listen(2)!;

        notifier.Notify(1);
        notifier.Notify(1);
        notifier.NotifyAll();

        await listener.Wait(Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        await other.Wait(Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

        var next = listener.Wait(Timeout.InfiniteTimeSpan, TestContext.Current.CancellationToken);
        Assert.False(next.IsCompleted);

        notifier.Notify(1);
        await next.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task WrongPause_StopsTheStart()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { ["Sync:SendAfterMilliseconds"] = "100" });

        Assert.Throws<InvalidOperationException>(() => factory.Services);
    }
}