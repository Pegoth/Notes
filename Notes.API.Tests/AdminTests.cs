using System.Net;
using Notes.API.Models.Responses.Admin.Sub;
using Notes.API.Models.Responses.Auth;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

public class AdminTests
{
    /// <summary>
    ///     Creates a user through the admin API. The client must be a fresh admin session.
    /// </summary>
    public static async Task<AdminUserData> CreateUser(HttpClient admin, string userName, string password, bool isAdmin = false)
    {
        var response = await admin.PostJson("/api/Admin/Users",
                                            new
                                            {
                                                userName,
                                                password,
                                                isAdmin
                                            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadJson<AdminUserData>();
    }

    [Theory]
    [InlineData("nobody", "a-valid-password")]
    [InlineData("admin", "")]
    [InlineData("admin", "short")]
    public async Task ResetPasswordVariable_ChangesNothingWithoutAUserAndAPassword(string userName, string password)
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>
        {
            ["RESET_PASSWORD"] = userName,
            ["DEFAULT_PASS"]   = password
        });

        await factory.CreateApiClient().LoginAsAdmin();
    }

    [Fact]
    public async Task ChangingYourself_Returns400Self()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, _) = await client.LoginAsAdmin();
        await CreateUser(client, "carol", "carol-password", true);
        await client.EnableTwoFactor(factory);

        // A code alone opens the admin page, but the user name and the password need the current password, in Settings
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.OK, (await client.PostJson("/api/Auth/Reauthenticate", new { code = factory.GetTwoFactorCode() })).StatusCode);

        var url = $"/api/Admin/Users/{me.UserId}";
        await (await client.PatchJson(url, new { userName                = "renamed" })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);
        await (await client.PatchJson(url, new { isAdmin                 = true })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);
        await (await client.PutJson($"{url}/Password", new { newPassword = "another-password" })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);
        await (await client.Delete($"{url}/TwoFactor")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);

        // Nothing changed, and the session is still there
        Assert.Equal(NotesApiFactory.AdminUserName, (await client.GetJson<MeResponse>("/api/Auth/Me")).UserName);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginAsAdminWithCode(factory.GetTwoFactorCode())).StatusCode);
    }

    [Fact]
    public async Task CreateUser_InvalidName_Returns400()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PostJson("/api/Admin/Users",
                                             new
                                             {
                                                 userName = "   ",
                                                 password = "a-password",
                                                 isAdmin  = false
                                             });

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task CreateUser_TakenName_Returns409()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PostJson("/api/Admin/Users",
                                             new
                                             {
                                                 userName = " Admin ",
                                                 password = "another-password",
                                                 isAdmin  = false
                                             });

        await response.AssertError(HttpStatusCode.Conflict, ErrorCodes.UserNameTaken);
    }

    [Fact]
    public async Task DeleteUser_RemovesTheUserAndTheirSessions()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        var bob = await CreateUser(admin, "bob", "bob-password");

        var bobClient = factory.CreateApiClient();
        await bobClient.Login("bob", "bob-password");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Delete($"/api/Admin/Users/{bob.Id}")).StatusCode);
        await (await admin.Delete($"/api/Admin/Users/{bob.Id}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        await (await bobClient.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await using var db = factory.CreateDbContext();
        Assert.False(db.Sessions.Any(s => s.UserId == bob.Id));
    }

    [Fact]
    public async Task Demotion_AppliesImmediately()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        var carol = await CreateUser(admin, "carol", "carol-password", true);

        var carolClient = factory.CreateApiClient();
        await carolClient.Login("carol", "carol-password");
        Assert.Equal(HttpStatusCode.OK, (await carolClient.Get("/api/Admin/Users")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PatchJson($"/api/Admin/Users/{carol.Id}", new { isAdmin = false })).StatusCode);

        await (await carolClient.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        Assert.False((await carolClient.GetJson<MeResponse>("/api/Auth/Me")).IsAdmin);
    }

    [Fact]
    public async Task LastAdminAndSelfGuards()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var (me, _) = await client.LoginAsAdmin();

        // The only admin
        await (await client.PatchJson($"/api/Admin/Users/{me.UserId}", new { isAdmin = false })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.LastAdmin);
        await (await client.Delete($"/api/Admin/Users/{me.UserId}")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.LastAdmin);

        // With another admin, still not yourself
        var other = await CreateUser(client, "carol", "carol-password", true);
        await (await client.PatchJson($"/api/Admin/Users/{me.UserId}", new { isAdmin = false })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);
        await (await client.Delete($"/api/Admin/Users/{me.UserId}")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);

        // Others can be demoted and deleted
        Assert.Equal(HttpStatusCode.NoContent, (await client.PatchJson($"/api/Admin/Users/{other.Id}", new { isAdmin = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.Delete($"/api/Admin/Users/{other.Id}")).StatusCode);

        var users = await client.GetJson<AdminUserData[]>("/api/Admin/Users");
        var admin = Assert.Single(users);
        Assert.True(admin.IsAdmin);
    }

    [Fact]
    public async Task NonAdmin_Returns403Forbidden()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await CreateUser(admin, "bob", "bob-password");

        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");

        // Never asked to reauthenticate, fresh or not
        await (await bob.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await (await bob.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task ResetPasswordVariable_KeepsTwoFactorAuthentication()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            string[] codes;
            await using (var factory = new NotesApiFactory(directory: directory))
            {
                var client = factory.CreateApiClient();
                await client.LoginAsAdmin();
                codes = await client.EnableTwoFactor(factory);
            }

            await using (var factory = new NotesApiFactory(directory: directory,
                                                           settings: new Dictionary<string, string>
                                                           {
                                                               ["RESET_PASSWORD"] = "admin",
                                                               ["DEFAULT_PASS"]   = "reset-password"
                                                           }))
            {
                var client = factory.CreateApiClient();
                await (await client.LoginRaw("admin", "reset-password")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);

                var response = await client.PostJson("/api/Auth/Login",
                                                     new
                                                     {
                                                         userName = "admin",
                                                         password = "reset-password",
                                                         code     = codes[0],
                                                         kind     = "Web"
                                                     });

                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task ResetPasswordVariable_ResetsOnceAtStartup()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            string adminToken, bobToken;
            await using (var factory = Start())
            {
                var admin = factory.CreateApiClient();
                adminToken = (await admin.LoginAsAdmin()).Token;
                await admin.CreateUser("bob", "bob-password");
                bobToken = (await factory.CreateApiClient().Login("bob", "bob-password")).Token;
            }

            // Every spelling of the name works, as at the login
            await using (var factory = Start(" Admin ", "first-reset"))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(factory, adminToken));
                Assert.Equal(HttpStatusCode.OK, await GetMe(factory, bobToken));

                var client = factory.CreateApiClient();
                await (await client.LoginRaw("admin", NotesApiFactory.AdminPassword)).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
                adminToken = (await client.Login("admin", "first-reset")).Token;

                Assert.Equal(HttpStatusCode.NoContent,
                             (await client.PutJson("/api/Account/Password",
                                                   new
                                                   {
                                                       currentPassword = "first-reset",
                                                       newPassword     = "my-own-password"
                                                   })).StatusCode);
            }

            // Left there: the changed password and the session stay
            await using (var factory = Start("admin", "first-reset"))
            {
                Assert.Equal(HttpStatusCode.OK, await GetMe(factory, adminToken));
                await factory.CreateApiClient().Login("admin", "my-own-password");
            }

            // Another password is another reset
            await using (var factory = Start("admin", "second-reset"))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(factory, adminToken));
                adminToken = (await factory.CreateApiClient().Login("admin", "second-reset")).Token;
            }

            // A start without the variable forgets the reset, so the same one works again
            await using (var factory = Start())
            {
                Assert.Equal(HttpStatusCode.OK, await GetMe(factory, adminToken));
            }

            await using (var factory = Start("admin", "second-reset"))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await GetMe(factory, adminToken));
                await factory.CreateApiClient().Login("admin", "second-reset");
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }

        NotesApiFactory Start(string? userName = null, string password = NotesApiFactory.AdminPassword)
        {
            var settings = new Dictionary<string, string> { ["DEFAULT_PASS"] = password };
            if (userName is not null)
                settings["RESET_PASSWORD"] = userName;

            return new(directory: directory, settings: settings);
        }

        static async Task<HttpStatusCode> GetMe(NotesApiFactory factory, string token)
        {
            var client = factory.CreateApiClient(false);
            client.DefaultRequestHeaders.Add("Cookie", $"{NotesApiFactory.CookieName}={token}");
            return (await client.Get("/api/Auth/Me")).StatusCode;
        }
    }

    [Fact]
    public async Task ResetPassword_RevokesTheTargetsSessions()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        var bob = await CreateUser(admin, "bob", "bob-password");

        var bobClient = factory.CreateApiClient();
        await bobClient.Login("bob", "bob-password");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutJson($"/api/Admin/Users/{bob.Id}/Password", new { newPassword = "reset-password" })).StatusCode);

        await (await bobClient.Get("/api/Auth/Me")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        await bobClient.Login("bob", "reset-password");
        Assert.Equal(HttpStatusCode.OK, (await admin.Get("/api/Auth/Me")).StatusCode);
    }

    [Fact]
    public async Task StaleSession_Returns403ReauthenticationRequiredUntilReauthenticated()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        // Fresh right after login, and Me says until when
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Admin/Users")).StatusCode);
        var freshUntil = (await client.GetJson<MeResponse>("/api/Auth/Me")).FreshUntil;
        Assert.NotNull(freshUntil);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(1), freshUntil.Value, TimeSpan.FromSeconds(1));

        // Development uses a 1 minute window
        factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await (await client.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);

        await (await client.PostJson("/api/Auth/Reauthenticate", new { password = "wrong" })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);

        var reauthenticated = await client.PostJson("/api/Auth/Reauthenticate", new { password = NotesApiFactory.AdminPassword });
        Assert.Equal(HttpStatusCode.OK, reauthenticated.StatusCode);
        var validUntil = (await reauthenticated.ReadJson<ReauthenticateResponse>()).ValidUntil;
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(1), validUntil, TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Admin/Users")).StatusCode);

        // The session itself never needed the fresh window, and Me reports the new one
        Assert.Equal(validUntil, (await client.GetJson<MeResponse>("/api/Auth/Me")).FreshUntil);
    }

    [Fact]
    public async Task Users_ListsLastSeenAndNoteCount()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await CreateUser(client, "bob", "bob-password");

        var users = await client.GetJson<AdminUserData[]>("/api/Admin/Users");

        Assert.Equal(["admin", "bob"], users.Select(u => u.UserName));
        Assert.NotNull(users[0].LastSeenAt);
        Assert.Null(users[1].LastSeenAt);
        Assert.All(users, u => Assert.Equal(0, u.NoteCount));
    }
}