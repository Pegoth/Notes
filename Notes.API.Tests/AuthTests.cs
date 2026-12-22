using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Notes.API.Models.Responses.Auth;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class AuthTests
{
    [Theory]
    [InlineData(SessionKind.Web, 30)]
    [InlineData(SessionKind.App, 180)]
    public async Task Login_SetsSessionCookieWithSecureFlags(SessionKind kind, int days)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        var response = await client.LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, kind, "Pixel");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.ReadJson<MeResponse>();
        Assert.Equal(NotesApiFactory.AdminUserName, me.UserName);
        Assert.True(me.IsAdmin);
        Assert.Equal(kind, me.SessionKind);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(1), me.FreshUntil);

        var cookie = response.GetSessionSetCookie();
        Assert.NotNull(cookie);
        var attributes = cookie.Split(';').Skip(1).Select(a => a.Trim().ToLowerInvariant()).ToList();
        Assert.Contains("httponly", attributes);
        Assert.Contains("secure", attributes);
        Assert.Contains("samesite=strict", attributes);
        Assert.Contains("path=/", attributes);
        Assert.Contains($"max-age={days * 24 * 60 * 60}", attributes);
        Assert.DoesNotContain(attributes, a => a.StartsWith("domain", StringComparison.Ordinal));

        // 32 random bytes in base64url
        Assert.Equal(43, response.GetSessionCookie()!.Length);
    }

    [Fact]
    public async Task Login_DeviceKind_Returns400()
    {
        await using var factory = new NotesApiFactory();

        var response = await factory.CreateApiClient().LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.Device);

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Login_Failures_AreLoggedWithoutTheTypedName()
    {
        await using var factory = new NotesApiFactory();
        var             logs    = new LogCollector();
        await using var logged  = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(logs)));
        var             client  = logged.CreateClient(new() { BaseAddress = new("https://localhost") });
        client.DefaultRequestHeaders.Add(ClientProtocol.HeaderName, ClientProtocol.Current.ToString());

        // A line break would forge a log line, and people type their password into the name field by mistake
        for (var i = 0; i < 6; i++)
            await client.LoginRaw("typed-name\nUser 1 logged in", "wrong");

        await client.LoginRaw(NotesApiFactory.AdminUserName, "wrong");

        Assert.DoesNotContain(logs.Messages, m => m.Contains("typed-name"));
        Assert.Equal(5, logs.Messages.Count(m => m.StartsWith("Failed login for an unknown user name", StringComparison.Ordinal)));
        Assert.Single(logs.Messages, m => m.StartsWith("Login refused for an unknown user name", StringComparison.Ordinal));
        Assert.Single(logs.Messages, m => m.StartsWith("Failed login for user 1 ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Login_SixthFailure_Returns429UntilTheWindowPasses()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        // The user name is normalized, so case and spaces don't get around the lockout
        for (var i = 0; i < 5; i++)
            await (await client.LoginRaw(i % 2 == 0
                                             ? "admin"
                                             : " ADMIN ",
                                         "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);

        // Locked out even with the right password
        var locked = await client.LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword);
        await locked.AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);
        Assert.NotNull(locked.Headers.RetryAfter?.Delta);
        Assert.InRange(locked.Headers.RetryAfter.Delta.Value, TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15));

        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await client.LoginAsAdmin();
    }

    [Fact]
    public async Task Login_StoresOnlyTheTokenHash()
    {
        await using var factory = new NotesApiFactory();
        var (me, token) = await factory.CreateApiClient().LoginAsAdmin();

        await using var db      = factory.CreateDbContext();
        var             session = db.Sessions.Single(s => s.Id == me.SessionId);
        Assert.Equal(32, session.TokenHash.Length);
        Assert.Equal(SHA256.HashData(Base64Url.DecodeFromChars(token)), session.TokenHash);
    }

    [Fact]
    public async Task Login_UnknownUserNames_AreLockedOutToo()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        for (var i = 0; i < 5; i++)
            await (await client.LoginRaw("nobody", "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);

        await (await client.LoginRaw("nobody", "wrong")).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);

        // Other names are not affected
        await client.LoginAsAdmin();
    }

    [Fact]
    public async Task Login_WrongPasswordOrUnknownUser_Returns401InvalidCredentials()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        await (await client.LoginRaw(NotesApiFactory.AdminUserName, "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        await (await client.LoginRaw("nobody", "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task Logout_RevokesTheSessionImmediately()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, token) = await client.LoginAsAdmin();

        // Cache the session
        var replay = factory.CreateClientWithToken(token);
        Assert.Equal(me.SessionId, (await replay.GetJson<MeResponse>("/api/Auth/Me")).SessionId);

        var logout = await client.PostJson("/api/Auth/Logout");
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", logout.GetSessionSetCookie(), StringComparison.OrdinalIgnoreCase);

        await (await client.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);

        // The old cookie is refused and cleared
        var refused = await replay.Get("/api/Auth/Me");
        await refused.AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        Assert.Contains("expires=Thu, 01 Jan 1970", refused.GetSessionSetCookie(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MalformedCookie_Returns401()
    {
        await using var factory = new NotesApiFactory();

        await (await factory.CreateClientWithToken("garbage").Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await (await factory.CreateClientWithToken(new('A', 43)).Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Me_WithoutSession_Returns401Unauthorized()
    {
        await using var factory = new NotesApiFactory();

        var response = await factory.CreateApiClient().Get("/api/Auth/Me");

        await response.AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Session_SlidesItsExpiryAndReissuesTheCookie()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        // Within the first hour nothing is written
        factory.Clock.Advance(TimeSpan.FromMinutes(30));
        var quiet = await client.Get("/api/Auth/Me");
        Assert.Equal(HttpStatusCode.OK, quiet.StatusCode);
        Assert.Null(quiet.GetSessionSetCookie());

        // Later, the expiry slides and the cookie's Max-Age follows
        factory.Clock.Advance(TimeSpan.FromDays(29));
        var renewed = await client.Get("/api/Auth/Me");
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Contains($"max-age={30 * 24 * 60 * 60}", renewed.GetSessionSetCookie(), StringComparison.OrdinalIgnoreCase);

        // Past the original 30 days, still valid
        factory.Clock.Advance(TimeSpan.FromDays(29));
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Auth/Me")).StatusCode);

        // Unused for longer than the lifetime, expired
        factory.Clock.Advance(TimeSpan.FromDays(31));
        await (await client.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }
}