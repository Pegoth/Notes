using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Admin.Sub;
using Notes.API.Models.Responses.Auth;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class TwoFactorTests
{
    private const string Url = TwoFactorExtensions.Url;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Enable_LogsOutOtherSessionsOnlyWhenAsked(bool logOutOtherSessions)
    {
        await using var factory = new NotesApiFactory();
        var             app     = factory.CreateApiClient();
        await app.LoginAsAdmin(SessionKind.App);
        var device = await (await app.PostJson("/api/Account/DeviceSession", new { deviceName = "Pixel" })).ReadJson<DeviceSessionCreateResponse>();

        var other = factory.CreateApiClient();
        await other.LoginAsAdmin();

        await app.EnableTwoFactor(factory, logOutOtherSessions);

        Assert.Equal(logOutOtherSessions
                         ? HttpStatusCode.Unauthorized
                         : HttpStatusCode.OK,
                     (await other.Get("/api/Auth/Me")).StatusCode);

        // This session and its widgets go on without a code
        Assert.Equal(HttpStatusCode.OK, (await app.Get("/api/Auth/Me")).StatusCode);
        var widget = factory.CreateApiClient(false);
        widget.DefaultRequestHeaders.Authorization = new("Device", device.Token);
        Assert.Equal(HttpStatusCode.OK, (await widget.Get("/api/Widget")).StatusCode);
    }

    private static Task<HttpResponseMessage> Confirm(HttpClient client, string action, string password, string code)
        => client.PostJson($"{Url}/{action}",
                           new
                           {
                               password,
                               code
                           });

    [Fact]
    public async Task Admin_TurnsOffAnotherUsersTwoFactor_ButNotTheirOwn()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var (me, _) = await admin.LoginAsAdmin();
        var bob = await AdminTests.CreateUser(admin, "bob", "bob-password");

        var bobClient = factory.CreateApiClient();
        await bobClient.Login("bob", "bob-password");
        await bobClient.EnableTwoFactor(factory, password: "bob-password");

        var users = await admin.GetJson<AdminUserData[]>("/api/Admin/Users");
        Assert.Equal(["bob"], users.Where(u => u.TwoFactorEnabled).Select(u => u.UserName));

        await (await bobClient.Delete($"/api/Admin/Users/{me.UserId}/TwoFactor")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await (await admin.Delete($"/api/Admin/Users/{me.UserId}/TwoFactor")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.Self);
        await (await admin.Delete("/api/Admin/Users/999/TwoFactor")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Delete($"/api/Admin/Users/{bob.Id}/TwoFactor")).StatusCode);
        Assert.DoesNotContain(await admin.GetJson<AdminUserData[]>("/api/Admin/Users"), u => u.TwoFactorEnabled);

        await factory.CreateApiClient().Login("bob", "bob-password");
    }

    [Fact]
    public async Task Database_HoldsOnlyTheHashesOfTheRecoveryCodes()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var codes = await client.EnableTwoFactor(factory);

        await using var db = factory.CreateDbContext();
        Assert.Equal(codes.Select(c => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(c.Replace("-", ""))))).Order(),
                     db.RecoveryCodes.Select(c => c.CodeHash).AsEnumerable().Select(Convert.ToHexString).Order());
    }

    [Fact]
    public async Task DeleteUser_RemovesTheirTwoFactor()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        var bob = await AdminTests.CreateUser(admin, "bob", "bob-password");

        var bobClient = factory.CreateApiClient();
        await bobClient.Login("bob", "bob-password");
        await bobClient.EnableTwoFactor(factory, password: "bob-password");

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Delete($"/api/Admin/Users/{bob.Id}")).StatusCode);

        await using var db = factory.CreateDbContext();
        Assert.Empty(db.TwoFactors);
        Assert.Empty(db.RecoveryCodes);
    }

    [Fact]
    public async Task Disable_NeedsThePasswordAndACode()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var recoveryCodes = await client.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));

        var code = factory.GetTwoFactorCode();
        await (await Confirm(client, "Disable", "wrong", code)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
        await (await Confirm(client, "Disable", NotesApiFactory.AdminPassword, factory.GetTwoFactorCode(10))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        Assert.True((await client.GetJson<TwoFactorResponse>(Url)).Enabled);

        Assert.Equal(HttpStatusCode.NoContent, (await Confirm(client, "Disable", NotesApiFactory.AdminPassword, code)).StatusCode);
        Assert.False((await client.GetJson<TwoFactorResponse>(Url)).Enabled);
        await using (var db = factory.CreateDbContext())
        {
            Assert.Empty(db.TwoFactors);
            Assert.Empty(db.RecoveryCodes);
        }

        await factory.CreateApiClient().LoginAsAdmin();
        await (await Confirm(client, "Disable", NotesApiFactory.AdminPassword, recoveryCodes[0])).AssertError(HttpStatusCode.Conflict, ErrorCodes.TwoFactorChanged);
    }

    [Fact]
    public async Task Disable_WorksWithARecoveryCode_AndItCanBeTurnedOnAgain()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var recoveryCodes = await client.EnableTwoFactor(factory);

        Assert.Equal(HttpStatusCode.NoContent, (await Confirm(client, "Disable", NotesApiFactory.AdminPassword, recoveryCodes[0])).StatusCode);

        await client.EnableTwoFactor(factory);
        Assert.Equal(10, (await client.GetJson<TwoFactorResponse>(Url)).RecoveryCodesLeft);
    }

    [Fact]
    public async Task Login_ACodeWorksOnce_AndEarlierOnesNotAfterIt()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(2));

        // A phone whose clock is 30 seconds ahead
        var ahead = factory.GetTwoFactorCode(1);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsAdminWithCode(ahead)).StatusCode);
        await (await client.LoginAsAdminWithCode(ahead)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        await (await client.LoginAsAdminWithCode(factory.GetTwoFactorCode())).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);

        // A phone whose clock is 30 seconds behind
        factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await (await client.LoginAsAdminWithCode(factory.GetTwoFactorCode(-2))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsAdminWithCode(factory.GetTwoFactorCode(-1))).StatusCode);
    }

    [Fact]
    public async Task Login_ARecoveryCodeWorksOnce()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var codes = await client.EnableTwoFactor(factory);

        // However it is typed
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsAdminWithCode(codes[3].ToLowerInvariant().Replace('-', ' '))).StatusCode);
        await (await client.LoginAsAdminWithCode(codes[3])).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);

        Assert.Equal(9, (await client.GetJson<TwoFactorResponse>(Url)).RecoveryCodesLeft);
    }

    [Fact]
    public async Task Login_AsksForACodeOnlyAfterTheRightPassword()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromSeconds(30));

        var login = factory.CreateApiClient();
        var code  = factory.GetTwoFactorCode();

        // A wrong password gets the same answer as without two-factor authentication
        await (await login.LoginWithCode("admin", "wrong", null)).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);
        await (await login.LoginWithCode("admin", "wrong", code)).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.InvalidCredentials);

        var required = await login.LoginAsAdminWithCode(" ");
        await required.AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
        Assert.Null(required.GetSessionCookie());

        // The wrong password didn't use the code up
        var response = await login.LoginAsAdminWithCode(code);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.GetSessionCookie());
    }

    [Fact]
    public async Task Login_TwoRequestsWithTheSameCode_OnlyOneGetsIn()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var recoveryCode = (await client.EnableTwoFactor(factory))[0];
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        foreach (var code in new[] { factory.GetTwoFactorCode(), recoveryCode })
        {
            var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => factory.CreateApiClient().LoginAsAdminWithCode(code)));
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Login_WithoutTwoFactor_IgnoresACode()
    {
        await using var factory = new NotesApiFactory();

        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginAsAdminWithCode("123456")).StatusCode);
    }

    [Fact]
    public async Task Login_WrongCodes_LockTheUserOut()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var recoveryCodes = await client.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));

        // The right password in between doesn't reset the count, and wrong recovery codes count too
        for (var i = 0; i < 5; i++)
            await (await client.LoginAsAdminWithCode(i % 2 == 0
                                                         ? factory.GetTwoFactorCode(10)
                                                         : "AAAA-AAAA-AAAA-AAAA")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);

        var locked = await client.LoginAsAdminWithCode(recoveryCodes[0]);
        await locked.AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);
        Assert.NotNull(locked.Headers.RetryAfter?.Delta);

        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsAdminWithCode(factory.GetTwoFactorCode())).StatusCode);
    }

    [Fact]
    public async Task Reauthenticate_TakesACodeInsteadOfThePassword()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.EnableTwoFactor(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await (await client.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);

        await (await client.PostJson("/api/Auth/Reauthenticate", new { password = NotesApiFactory.AdminPassword })).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
        await (await client.PostJson("/api/Auth/Reauthenticate", new { code     = factory.GetTwoFactorCode(10) })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);

        var response = await client.PostJson("/api/Auth/Reauthenticate", new { code = factory.GetTwoFactorCode() });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(1), (await response.ReadJson<ReauthenticateResponse>()).ValidUntil);
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Admin/Users")).StatusCode);
    }

    [Fact]
    public async Task Reauthenticate_WithoutTwoFactor_NeedsThePassword()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        await (await client.PostJson("/api/Auth/Reauthenticate", new { code = "123456" })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
        Assert.Equal(HttpStatusCode.OK, (await client.PostJson("/api/Auth/Reauthenticate", new { password = NotesApiFactory.AdminPassword })).StatusCode);
    }

    [Fact]
    public async Task RecoveryCodes_AreReplacedTogether()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var old = await client.EnableTwoFactor(factory);

        var response = await Confirm(client, "RecoveryCodes", NotesApiFactory.AdminPassword, old[0]);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var codes = (await response.ReadJson<RecoveryCodesResponse>()).RecoveryCodes;
        Assert.Equal(10, codes.Length);
        Assert.Empty(codes.Intersect(old));

        await (await client.LoginAsAdminWithCode(old[1])).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsAdminWithCode(codes[0])).StatusCode);
    }

    [Fact]
    public async Task ResetTwoFactorSetting_TurnsItOffAtStartup()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            await using (var factory = new NotesApiFactory(directory: directory))
            {
                var client = factory.CreateApiClient();
                await client.LoginAsAdmin();
                await client.EnableTwoFactor(factory);
            }

            // Someone else's name changes nothing
            await using (var factory = new NotesApiFactory(directory: directory, settings: new Dictionary<string, string> { ["RESET_TWO_FACTOR"] = "nobody" }))
            {
                await (await factory.CreateApiClient().LoginAsAdminWithCode(null)).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
            }

            await using (var factory = new NotesApiFactory(directory: directory, settings: new Dictionary<string, string> { ["RESET_TWO_FACTOR"] = " Admin " }))
            {
                await factory.CreateApiClient().LoginAsAdmin();
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Setup_BelongsToItsSessionAndExpires()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { ["Auth:ReauthenticationMinutes"] = "60" });
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var setup  = await (await client.StartTwoFactor()).ReadJson<TwoFactorSetupResponse>();
        var secret = TwoFactorExtensions.FromBase32(setup.Key);

        var other = factory.CreateApiClient();
        await other.LoginAsAdmin();
        await (await other.EnableTwoFactorRaw(Totp.GetCode(secret, Totp.GetStep(factory.Clock.GetUtcNow())))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.TwoFactorSetupExpired);

        factory.Clock.Advance(TimeSpan.FromMinutes(30));
        await (await client.EnableTwoFactorRaw(Totp.GetCode(secret, Totp.GetStep(factory.Clock.GetUtcNow())))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.TwoFactorSetupExpired);
    }

    [Fact]
    public async Task Setup_NeedsThePassword_AlsoRightAfterTheLogin()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        await (await client.PostJson($"{Url}/Setup")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        await (await client.StartTwoFactor("wrong")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
        await (await client.EnableTwoFactorRaw("123456")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.TwoFactorSetupExpired);

        // The password is enough, however old the login is
        factory.Clock.Advance(TimeSpan.FromDays(1));
        await client.EnableTwoFactor(factory);
    }

    [Fact]
    public async Task Setup_TurnsOnOnlyWithAValidCode()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        Assert.False((await client.GetJson<TwoFactorResponse>(Url)).Enabled);

        var setup = await (await client.StartTwoFactor()).ReadJson<TwoFactorSetupResponse>();
        Assert.Equal(32, setup.Key.Length);
        Assert.Equal($"otpauth://totp/Notes:admin?secret={setup.Key}&issuer=Notes", setup.Uri);

        // Started but not finished: off, and the login needs no code
        Assert.False((await client.GetJson<TwoFactorResponse>(Url)).Enabled);
        await factory.CreateApiClient().LoginAsAdmin();

        var secret = TwoFactorExtensions.FromBase32(setup.Key);
        var step   = Totp.GetStep(factory.Clock.GetUtcNow());
        await (await client.EnableTwoFactorRaw(Totp.GetCode(secret, step + 5))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        Assert.False((await client.GetJson<TwoFactorResponse>(Url)).Enabled);

        // Typed the way apps show it
        var code     = Totp.GetCode(secret, step);
        var response = await client.EnableTwoFactorRaw($"{code[..3]} {code[3..]}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var codes = (await response.ReadJson<RecoveryCodesResponse>()).RecoveryCodes;
        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[A-Z2-7]{4}(-[A-Z2-7]{4}){3}$", c));

        var status = await client.GetJson<TwoFactorResponse>(Url);
        Assert.True(status.Enabled);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, status.EnabledAt);
        Assert.Equal(10, status.RecoveryCodesLeft);

        // The code that turned it on is used up
        await (await factory.CreateApiClient().LoginAsAdminWithCode(code)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
    }

    [Fact]
    public async Task Setup_WhenItIsOn_Returns409()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.EnableTwoFactor(factory);

        await (await client.StartTwoFactor()).AssertError(HttpStatusCode.Conflict, ErrorCodes.TwoFactorChanged);
        await (await client.EnableTwoFactorRaw("123456")).AssertError(HttpStatusCode.Conflict, ErrorCodes.TwoFactorChanged);
    }
}