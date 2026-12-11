using System.Net;
using System.Net.Http.Headers;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Widget;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class WidgetTests
{
    /// <summary>
    ///     A client without cookies that authenticates with a new device session of the app session in <paramref name="app" />.
    /// </summary>
    private static async Task<HttpClient> CreateWidgetClient(NotesApiFactory factory, HttpClient app)
    {
        var device = await (await app.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();
        var client = factory.CreateApiClient(false, false);
        client.DefaultRequestHeaders.Authorization = new("Device", device.Token);
        return client;
    }

    private static Task<HttpResponseMessage> GetWithETag(HttpClient client, EntityTagHeaderValue etag)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/Widget");
        request.Headers.IfNoneMatch.Add(etag);
        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("W/\"0\"")]
    public async Task Widget_WildcardOrWeakETag_Returns304(string ifNoneMatch)
    {
        await using var factory = new NotesApiFactory();
        var             app     = factory.CreateApiClient();
        await app.LoginAsAdmin(SessionKind.App);
        var widget = await CreateWidgetClient(factory, app);

        // Nothing was pushed, so the revision is 0
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/Widget");
        request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        var response = await widget.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotModified, response.StatusCode);
        Assert.Equal("\"0\"", response.Headers.ETag?.Tag);
        Assert.True(response.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task Sync_DeviceToken_IsRefused()
    {
        await using var factory = new NotesApiFactory();
        var             app     = factory.CreateApiClient();
        await app.LoginAsAdmin(SessionKind.App);
        var widget = await CreateWidgetClient(factory, app);

        await (await widget.Get("/api/Sync?since=0")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await widget.PushRaw()).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Widget_CookieSession_IsRefused()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin(SessionKind.App);

        await (await client.Get("/api/Widget")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Widget_IsRateLimitedPerUser()
    {
        await using var factory = new NotesApiFactory();
        var             app     = factory.CreateApiClient();
        await app.LoginAsAdmin(SessionKind.App);
        var widget = await CreateWidgetClient(factory, app);

        // More than the per-IP limit of anonymous requests (10/s), but within the per-user one (30/s)
        var responses = await Task.WhenAll(Enumerable.Range(0, 15).Select(_ => widget.Get("/api/Widget")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [Fact]
    public async Task Widget_ReturnsLiveDataSorted_And304UntilSomethingChanges()
    {
        await using var factory = new NotesApiFactory();
        var             app     = factory.CreateApiClient();
        await app.LoginAsAdmin(SessionKind.App);
        var widget = await CreateWidgetClient(factory, app);

        var alpha   = Guid.CreateVersion7();
        var beta    = Guid.CreateVersion7();
        var deleted = Guid.CreateVersion7();
        var first   = Guid.CreateVersion7();
        var second  = Guid.CreateVersion7();
        var third   = Guid.CreateVersion7();
        var gone    = Guid.CreateVersion7();
        var pinned  = Guid.CreateVersion7();
        await app.Push([Changes.Group(alpha, "Alpha", sortKey: "b"), Changes.Group(beta, "beta", sortKey: "a", hiddenFromHome: true), Changes.Group(deleted, "Deleted", sortKey: "0")],
        [
            Changes.Note(third, sortKey: "b", groupId: beta),
            Changes.Note(second, sortKey: "a"),
            Changes.Checklist(first, [Changes.Item(Guid.CreateVersion7(), "Entry", collapsed: true)], sortKey: "B"),
            Changes.Note(gone, sortKey: "0"),
            Changes.Note(pinned, sortKey: "z", pinned: true)
        ]);

        await app.Push([Changes.Group(deleted, "Deleted", 1, true)], [Changes.Note(gone, 1, deleted: true)]);

        var response = await widget.Get("/api/Widget");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"2\"", response.Headers.ETag?.Tag);
        Assert.True(response.Headers.CacheControl?.NoCache);
        var data = await response.ReadJson<WidgetResponse>();
        Assert.Equal(2, data.Revision);

        // The manual order, not the names
        Assert.Equal(["beta", "Alpha"], data.Groups.Select(g => g.Name));
        Assert.Equal([true, false], data.Groups.Select(g => g.HiddenFromHome));

        // Pinned first; ordinal: upper case sorts before lower case
        Assert.Equal([pinned, first, second, third], data.Notes.Select(n => n.Id));
        Assert.Equal([true, false, false, false], data.Notes.Select(n => n.Pinned));
        Assert.Equal(beta, data.Notes[3].GroupId);
        Assert.Equal(NoteType.Checklist, data.Notes[1].Type);
        Assert.True(data.Notes[1].Items?[0].Collapsed);

        var notModified = await GetWithETag(widget, response.Headers.ETag!);
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.Equal("\"2\"", notModified.Headers.ETag?.Tag);
        Assert.True(notModified.Headers.CacheControl?.NoCache);

        await app.Push(notes: [Changes.Note(second, 1, "Changed", sortKey: "a")]);

        var changed = await GetWithETag(widget, response.Headers.ETag!);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal("\"3\"", changed.Headers.ETag?.Tag);
        Assert.Equal("Changed", (await changed.ReadJson<WidgetResponse>()).Notes[2].Title);
    }
}