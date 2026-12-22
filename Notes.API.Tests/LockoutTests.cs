using System.Net;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Notes.API.Models.Responses;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

/// <summary>
///     Who the lockout after failed passwords and codes stops: strangers together, and the user's own sessions and devices apart from them.
/// </summary>
public class LockoutTests
{
    private const string DeviceCookiePrefix = $"{NotesApiFactory.CookieName}_device_";

    [Theory]
    [InlineData(null, null)]
    [InlineData("192.0.2.1", "192.0.2.1")]
    [InlineData("::ffff:192.0.2.1", "192.0.2.1")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    public void RateLimitAddress_CutsOnlyIPv6(string? address, string? expected)
    {
        var context = new DefaultHttpContext
        {
            Connection =
            {
                RemoteIpAddress = address is null
                                      ? null
                                      : IPAddress.Parse(address)
            }
        };

        Assert.Equal(expected, context.GetRateLimitAddress());
    }

    /// <summary>
    ///     Fails logins from devices that the server doesn't know until they are locked out.
    /// </summary>
    private static async Task LockOutStrangers(NotesApiFactory factory)
    {
        var stranger = factory.CreateApiClient();
        for (var i = 0; i < 5; i++)
            await (await stranger.LoginRaw("admin", "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
    }

    /// <summary>
    ///     The device cookie set by the response as <c>name=value</c>, or null.
    /// </summary>
    private static string? GetDeviceCookie(HttpResponseMessage response)
        => response.Headers.TryGetValues("Set-Cookie", out var values)
               ? values.FirstOrDefault(v => v.StartsWith(DeviceCookiePrefix, StringComparison.Ordinal))?.Split(';')[0]
               : null;

    /// <summary>
    ///     A wrong login from the given address. Returns the error code.
    /// </summary>
    private static async Task<string?> LoginFrom(NotesApiFactory factory, string address, string userName)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            userName,
            password = "wrong",
            kind     = "Web"
        });

        var context = await factory.Server.SendAsync(c =>
                                                     {
                                                         c.Connection.RemoteIpAddress                 = IPAddress.Parse(address);
                                                         c.Request.Method                             = HttpMethod.Post.Method;
                                                         c.Request.Scheme                             = Uri.UriSchemeHttps;
                                                         c.Request.Host                               = new("localhost");
                                                         c.Request.Path                               = "/api/Auth/Login";
                                                         c.Request.ContentType                        = MediaTypeNames.Application.Json;
                                                         c.Request.ContentLength                      = body.Length;
                                                         c.Request.Headers[ClientProtocol.HeaderName] = ClientProtocol.Current.ToString();
                                                         c.Request.Body                               = new MemoryStream(body);
                                                     },
                                                     TestContext.Current.CancellationToken);

        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        return JsonSerializer.Deserialize<ErrorResponse>(await reader.ReadToEndAsync(TestContext.Current.CancellationToken), TestExtensions.Json)?.Code;
    }

    [Fact]
    public async Task DeviceCookie_ComesWithACompleteLoginAndWithARenewal()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             first   = await client.LoginRaw("admin", "admin");
        var             token   = first.GetSessionCookie()!;
        await client.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        // Not after the password alone
        var withoutCode = await factory.CreateApiClient().LoginAsAdminWithCode(null);
        await withoutCode.AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
        Assert.Null(GetDeviceCookie(withoutCode));
        var login = await factory.CreateApiClient().LoginAsAdminWithCode(factory.GetTwoFactorCode());
        Assert.NotNull(GetDeviceCookie(login));

        // A device that signed in before there were such cookies gets one when its session is renewed. It tells when that login was
        var old = factory.CreateClientWithToken(token);
        Assert.Null(GetDeviceCookie(await old.Get("/api/Auth/Me")));
        factory.Clock.Advance(TimeSpan.FromHours(2));
        var renewed = await old.Get("/api/Auth/Me");
        Assert.NotNull(GetDeviceCookie(renewed));
        Assert.Equal(GetDeviceCookie(first), GetDeviceCookie(renewed));
        Assert.NotEqual(GetDeviceCookie(login), GetDeviceCookie(renewed));

        var header = renewed.Headers.GetValues("Set-Cookie").Single(v => v.StartsWith(DeviceCookiePrefix, StringComparison.Ordinal));
        foreach (var attribute in new[] { "max-age=31536000", "path=/", "secure", "samesite=strict", "httponly" })
            Assert.Contains(attribute, header, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeviceCookie_OfAnotherUserOrForged_IsAStranger()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var (me, _) = await admin.LoginAsAdmin();
        await admin.CreateUser("bob", "bob-password");

        var bobsCookie = GetDeviceCookie(await factory.CreateApiClient().LoginRaw("bob", "bob-password"));
        Assert.NotNull(bobsCookie);
        await LockOutStrangers(factory);

        foreach (var value in new[] { bobsCookie.Split('=', 2)[1], "", "forged" })
        {
            var client = factory.CreateApiClient(false);
            client.DefaultRequestHeaders.Add("Cookie", $"{DeviceCookiePrefix}{me.UserId}={value}");
            await (await client.LoginRaw("admin", "admin")).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);
        }
    }

    [Fact]
    public async Task DeviceCookie_StaysValidAfterARestart()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            string? cookie;
            await using (var factory = new NotesApiFactory(directory: directory))
            {
                cookie = GetDeviceCookie(await factory.CreateApiClient().LoginRaw("admin", "admin"));
                Assert.NotNull(cookie);
            }

            await using (var factory = new NotesApiFactory(directory: directory))
            {
                await LockOutStrangers(factory);
                var client = factory.CreateApiClient(false);
                client.DefaultRequestHeaders.Add("Cookie", cookie);
                await client.LoginAsAdmin();
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task KnownDevicesAndSessions_ShareOneCount()
    {
        await using var factory = new NotesApiFactory();
        var             first   = factory.CreateApiClient();
        var             second  = factory.CreateApiClient();
        await first.LoginAsAdmin();
        await second.LoginAsAdmin();

        // Collecting devices or sessions gives no more guesses than one of them
        for (var i = 0; i < 2; i++)
        {
            await (await first.LoginRaw("admin", "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
            await (await second.PostJson("/api/Auth/Reauthenticate", new { password = "wrong" })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
        }

        await (await second.LoginRaw("admin", "wrong")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        await (await first.LoginRaw("admin", "admin")).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);

        // The others aren't affected by it
        await factory.CreateApiClient().LoginAsAdmin();
    }

    [Fact]
    public async Task LoginLimit_CountsAnIPv6NetworkAsOneAddress()
    {
        await using var factory = new NotesApiFactory();

        // Different user names, so only the limit per address applies
        for (var i = 0; i < 10; i++)
            Assert.Equal(ErrorCodes.InvalidCredentials, await LoginFrom(factory, $"2001:db8:1:2::{i + 1:x}", $"user{i}"));

        Assert.Equal(ErrorCodes.RateLimited, await LoginFrom(factory, "2001:db8:1:2:ffff::1", "user10"));
        Assert.Equal(ErrorCodes.InvalidCredentials, await LoginFrom(factory, "2001:db8:1:3::1", "user11"));
        Assert.Equal(ErrorCodes.InvalidCredentials, await LoginFrom(factory, "192.0.2.1", "user12"));
    }

    [Fact]
    public async Task ParallelGuesses_AreAllCounted()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => client.LoginRaw("admin", "wrong"))));
        var codes     = await Task.WhenAll(responses.Select(r => r.ReadErrorCode()));

        Assert.Equal(5, codes.Count(c => c == ErrorCodes.InvalidCredentials));
        Assert.Equal(5, codes.Count(c => c == ErrorCodes.TooManyFailedLogins));
    }

    [Fact]
    public async Task Strangers_DontLockOutTheUsersCodes()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = factory.CreateApiClient();
        await owner.LoginAsAdmin();
        await owner.EnableTwoFactor(factory);

        // They know the password, but have no code
        var stranger = factory.CreateApiClient();
        for (var i = 0; i < 5; i++)
            await (await stranger.LoginAsAdminWithCode(factory.GetTwoFactorCode(10))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await (await stranger.LoginAsAdminWithCode(factory.GetTwoFactorCode())).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);

        Assert.Equal(HttpStatusCode.OK, (await owner.PostJson("/api/Auth/Reauthenticate", new { code = factory.GetTwoFactorCode() })).StatusCode);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await owner.LoginAsAdminWithCode(factory.GetTwoFactorCode())).StatusCode);
    }

    [Fact]
    public async Task Strangers_DontLockOutTheUsersSessionsAndDevices()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = factory.CreateApiClient();
        await owner.LoginAsAdmin();
        await LockOutStrangers(factory);

        // A new device can't log in now, even with the right password
        await (await factory.CreateApiClient().LoginRaw("admin", "admin")).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);

        // The signed-in one can still confirm its password and change it, and log in again after a logout
        Assert.Equal(HttpStatusCode.OK, (await owner.PostJson("/api/Auth/Reauthenticate", new { password = "admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
                     (await owner.PutJson("/api/Account/Password",
                                          new
                                          {
                                              currentPassword = "admin",
                                              newPassword     = "a-new-password"
                                          })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostJson("/api/Auth/Logout")).StatusCode);
        await owner.Login("admin", "a-new-password");
    }
}