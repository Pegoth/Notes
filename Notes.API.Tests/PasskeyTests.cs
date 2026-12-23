using System.Buffers.Text;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Responses.Auth;
using Notes.API.Models.Responses.Info;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     Logging in and confirming with a passkey, adding and removing them, and turning them off for the server.
/// </summary>
public class PasskeyTests
{
    private const string AppOrigin = "android:apk-key-hash:";

    // The certificate of the released app, and one of an own build
    private const string ReleaseCertificate = "31D1BC236FBCDAC339FB56A62092D553F87C1028C3C90F63F6AD5DB00F562FEC";
    private const string OwnCertificate     = "00112233445566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<HttpClient> LoginAdmin(NotesApiFactory factory)
    {
        var client = factory.CreateApiClient();
        await client.LoginAsAdmin();
        return client;
    }

    /// <summary>
    ///     A code that wasn't used yet, half a minute later.
    /// </summary>
    private static string GetNextCode(NotesApiFactory factory)
    {
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        return factory.GetTwoFactorCode();
    }

    private static string GetAppOrigin(string certificate)
        => AppOrigin + Base64Url.EncodeToString(Convert.FromHexString(certificate));

    [Theory]
    [InlineData("site")]
    [InlineData("screen lock")]
    [InlineData("nonsense")]
    public async Task Add_RefusesWrongAnswers(string how)
    {
        await using var factory = new NotesApiFactory();
        var             client  = await LoginAdmin(factory);
        var             options = await client.StartPasskey();

        var passkey = new TestPasskey
        {
            Origin = how == "site"
                         ? "https://evil.example"
                         : TestPasskey.OwnOrigin,
            IsUserVerified = how != "screen lock"
        };

        await (await client.AddPasskeyRaw(options,
                                          how == "nonsense"
                                              ? "{}"
                                              : passkey.Create(options))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);

        Assert.Empty((await client.GetPasskeys()).Passkeys);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("https://localhost.evil.example")]
    [InlineData("https://sub.localhost")]
    [InlineData("http://192.168.1.10")]
    [InlineData("localhost")]
    [InlineData("null")]
    [InlineData("")]
    public async Task Login_RefusesOtherSites(string origin)
    {
        await using var factory = new NotesApiFactory();
        var (passkey, _) = await (await LoginAdmin(factory)).AddPasskey();
        passkey.Origin   = origin;

        await (await factory.CreateApiClient().LoginWithPasskey(passkey)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);
    }

    [Theory]
    [InlineData("frame")]
    [InlineData("screen lock")]
    [InlineData("other site's passkey")]
    [InlineData("signature")]
    [InlineData("other user")]
    [InlineData("other app")]
    public async Task Login_RefusesWrongAnswers(string how)
    {
        await using var factory = new NotesApiFactory();
        var             admin   = await LoginAdmin(factory);
        var (passkey, _) = await admin.AddPasskey();
        await admin.CreateUser("bob", "bob-password");
        var handle = passkey.UserHandle;

        switch (how)
        {
            case "frame":
                passkey.IsCrossOrigin = true;
                break;
            case "screen lock":
                passkey.IsUserVerified = false;
                break;
            case "other site's passkey":
                passkey.Site = "evil.example";
                break;
            case "signature":
                passkey.IsForged = true;
                break;
            case "other user":
                passkey.UserHandle = "notes-user-2";
                break;
            case "other app":
                passkey.Origin = GetAppOrigin(OwnCertificate);
                break;
        }

        var response = await factory.CreateApiClient().LoginWithPasskey(passkey);
        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);
        Assert.False(response.Headers.Contains("Set-Cookie"));

        // The same passkey still works when it answers right
        passkey.IsCrossOrigin  = false;
        passkey.IsUserVerified = true;
        passkey.Site           = "localhost";
        passkey.IsForged       = false;
        passkey.UserHandle     = handle;
        passkey.Origin         = TestPasskey.OwnOrigin;
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(passkey)).StatusCode);
    }

    [Theory]
    [InlineData("https://localhost:9852")]
    [InlineData("http://localhost:9853")]
    public async Task Login_AcceptsTheSiteOnAnyPort(string origin)
    {
        await using var factory = new NotesApiFactory();
        var (passkey, _) = await (await LoginAdmin(factory)).AddPasskey();
        passkey.Origin   = origin;

        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(passkey)).StatusCode);
    }

    [Theory]
    [InlineData(ReleaseCertificate)]
    [InlineData(OwnCertificate)]
    public async Task Login_AcceptsTheApp_AndOwnBuildsOfIt(string certificate)
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { ["Passkeys:AndroidCertificates:0"] = OwnCertificate.ToLowerInvariant() });
        var (passkey, _) = await (await LoginAdmin(factory)).AddPasskey(passkey: new() { Origin = GetAppOrigin(certificate) });

        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(passkey)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LoggingOutAStrangersOrLostDevice_DeletesWhatItAdded(bool isLost)
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        await owner.AddPasskey("Mine");

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var stranger = factory.CreateApiClient();
        var (me, _)      = await stranger.LoginAsAdmin();
        var (passkey, _) = await stranger.AddPasskey("Theirs");
        Assert.Equal([NoticeKind.NewLogin, NoticeKind.PasskeyAdded], (await owner.Pull(0)).Notices.Select(n => n.Kind).Order());

        if (isLost)
            await owner.Delete($"/api/Account/Sessions/{me.SessionId}?erase=true");
        else
            await owner.PostJson($"/api/Account/Notices/{(await owner.Pull(0)).Notices.Single(n => n.Kind is NoticeKind.NewLogin).Id}/LogOut");

        Assert.Equal("Mine", Assert.Single((await owner.GetPasskeys()).Passkeys).Name);
        Assert.DoesNotContain((await owner.Pull(0)).Notices, n => n.Kind is NoticeKind.PasskeyAdded);
        await (await factory.CreateApiClient().LoginWithPasskey(passkey)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.UnknownPasskey);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("1")]
    [InlineData(" True ")]
    public async Task Disabled_EverythingIsGone_AndBackWithoutTheVariable(string value)
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            var passkey = new TestPasskey();
            await using (var factory = new NotesApiFactory(directory: directory))
            {
                await (await LoginAdmin(factory)).AddPasskey(passkey: passkey);
            }

            await using (var factory = new NotesApiFactory(directory: directory, settings: new Dictionary<string, string> { ["DISABLE_PASSKEYS"] = value }))
            {
                var client = await LoginAdmin(factory);
                Assert.False((await client.GetJson<InfoResponse>("/api/Info")).Passkeys);

                var list = await client.GetPasskeys();
                Assert.False(list.Enabled);
                Assert.Empty(list.Passkeys);

                await (await client.PostJson("/api/Auth/Passkey/Options")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                await (await client.PostJson("/api/Auth/Passkey")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                await (await client.PostJson("/api/Auth/Reauthenticate/Options")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                await (await client.StartPasskeyRaw()).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                await (await client.PostJson(PasskeyExtensions.Url)).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                await (await client.Delete($"{PasskeyExtensions.Url}/1")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                await (await client.SetAskForCode(true, "123456")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
                Assert.Equal(HttpStatusCode.NotFound, (await client.Get(PasskeySetup.AssetLinksPath)).StatusCode);
            }

            await using (var factory = new NotesApiFactory(directory: directory, settings: new Dictionary<string, string> { ["DISABLE_PASSKEYS"] = "false" }))
            {
                Assert.True((await factory.CreateApiClient().GetJson<InfoResponse>("/api/Info")).Passkeys);
                Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(passkey)).StatusCode);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData("DISABLE_PASSKEYS", "yes")]
    [InlineData("DISABLE_PUBLIC_SHARING", "yes")]
    [InlineData("Passkeys:AndroidCertificates:0", "AB:CD")]
    public async Task WrongSettings_StopTheStart(string key, string value)
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { [key] = value });

        Assert.Throws<InvalidOperationException>(() => factory.Services);
    }

    [Fact]
    public async Task Add_NeedsThePassword_AndTheCode()
    {
        await using var factory = new NotesApiFactory();
        var             client  = await LoginAdmin(factory);

        await (await client.StartPasskeyRaw("wrong")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);

        await client.EnableTwoFactor(factory);
        await (await client.StartPasskeyRaw()).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
        await (await client.StartPasskeyRaw(code: "123456")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        await client.AddPasskey(code: GetNextCode(factory));

        Assert.Single((await client.GetPasskeys()).Passkeys);
    }

    [Fact]
    public async Task Add_StoresItOnce_ForTheSessionThatAsked()
    {
        await using var factory = new NotesApiFactory();
        var             client  = await LoginAdmin(factory);
        var             other   = await LoginAdmin(factory);
        var             passkey = new TestPasskey();
        var             options = await client.StartPasskey();

        await (await other.AddPasskeyRaw(options, passkey.Create(options))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);
        await (await client.AddPasskeyRaw(options, passkey.Create(options), " ")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        Assert.Equal(HttpStatusCode.OK, (await client.AddPasskeyRaw(options, passkey.Create(options), " Phone ")).StatusCode);
        await (await client.AddPasskeyRaw(options, new TestPasskey().Create(options))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);

        // The authenticator is asked not to make a second one, and the server wouldn't take the same one again
        var again = await client.StartPasskey();
        Assert.Contains(Base64Url.EncodeToString(passkey.CredentialId), again.Options);
        await (await client.AddPasskeyRaw(again, passkey.Create(again))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);

        var data = Assert.Single((await client.GetPasskeys()).Passkeys);
        Assert.Equal("Phone", data.Name);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, data.CreatedAt);
        Assert.Null(data.LastUsedAt);

        // Only the ways to reach it that exist are kept
        await using var db = factory.CreateDbContext();
        Assert.Equal(["internal"], db.Passkeys.Single().Transports);
    }

    [Fact]
    public async Task AskForCode_NeedsThePasswordAndACode()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        await (await owner.SetAskForCode(false, "123456")).AssertError(HttpStatusCode.Conflict, ErrorCodes.TwoFactorChanged);

        await owner.EnableTwoFactor(factory);
        await (await owner.SetAskForCode(false, GetNextCode(factory), "wrong")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
        await (await owner.SetAskForCode(false, "123456")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        Assert.True((await owner.GetPasskeys()).AsksForCode);
    }

    [Fact]
    public async Task AskForCode_Off_EndsWithTwoFactor()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        await owner.EnableTwoFactor(factory);
        await owner.SetAskForCode(false, GetNextCode(factory));

        await owner.PostJson($"{TwoFactorExtensions.Url}/Disable",
                             new
                             {
                                 password = "admin",
                                 code     = GetNextCode(factory)
                             });

        await owner.EnableTwoFactor(factory);
        Assert.True((await owner.GetPasskeys()).AsksForCode);
    }

    [Fact]
    public async Task AskForCode_Off_IsOnlyForPasskeys()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        var (passkey, _) = await owner.AddPasskey();
        await owner.EnableTwoFactor(factory);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.SetAskForCode(false, GetNextCode(factory))).StatusCode);
        Assert.False((await owner.GetPasskeys()).AsksForCode);

        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(passkey)).StatusCode);
        await (await factory.CreateApiClient().LoginRaw("admin", "admin")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
    }

    [Fact]
    public async Task AssetLinks_NameTheAppAndItsCertificates()
    {
        await using var factory  = new NotesApiFactory(settings: new Dictionary<string, string> { ["Passkeys:AndroidCertificates:0"] = OwnCertificate });
        var             response = await factory.CreateApiClient(clientHeader: false).Get(PasskeySetup.AssetLinksPath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.ToString());

        using var json      = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var       statement = json.RootElement.EnumerateArray().Single();
        var       target    = statement.GetProperty("target");
        Assert.Equal(["delegate_permission/common.handle_all_urls", "delegate_permission/common.get_login_creds"],
                     statement.GetProperty("relation").EnumerateArray().Select(r => r.GetString()));

        Assert.Equal("android_app", target.GetProperty("namespace").GetString());
        Assert.Equal("link.pegoth.notes", target.GetProperty("package_name").GetString());
        Assert.Equal([ReleaseCertificate, OwnCertificate], target.GetProperty("sha256_cert_fingerprints").EnumerateArray().Select(f => f.GetString()!.Replace(":", "")));
        Assert.All(target.GetProperty("sha256_cert_fingerprints").EnumerateArray(), f => Assert.Matches("^[0-9A-F]{2}(:[0-9A-F]{2}){31}$", f.GetString()));
    }

    [Fact]
    public async Task Delete_IsOnlyForTheOwner()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = await LoginAdmin(factory);
        var (passkey, data) = await admin.AddPasskey();
        await admin.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");

        Assert.Empty((await bob.GetPasskeys()).Passkeys);
        await (await bob.Delete($"{PasskeyExtensions.Url}/{data.Id}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Delete($"{PasskeyExtensions.Url}/{data.Id}")).StatusCode);
        Assert.Empty((await admin.GetPasskeys()).Passkeys);

        // The browser may tell the password manager then, which it mustn't for one that is only refused
        await (await factory.CreateApiClient().LoginWithPasskey(passkey)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.UnknownPasskey);
    }

    [Fact]
    public async Task Login_NeedsNoUserName()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = await LoginAdmin(factory);
        await admin.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");
        await admin.AddPasskey();
        var (passkey, _) = await bob.AddPasskey(password: "bob-password");

        factory.Clock.Advance(TimeSpan.FromHours(1));
        var client   = factory.CreateApiClient();
        var response = await client.LoginWithPasskey(passkey);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var me = await response.ReadJson<MeResponse>();
        Assert.Equal("bob", me.UserName);
        Assert.False(me.IsAdmin);
        Assert.True(me.FreshUntil > factory.Clock.GetUtcNow().UtcDateTime);
        Assert.Equal(me.SessionId, (await client.GetJson<MeResponse>("/api/Auth/Me")).SessionId);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, Assert.Single((await client.GetPasskeys()).Passkeys).LastUsedAt);
    }

    [Fact]
    public async Task Login_OfACopiedPasskey_IsRefused()
    {
        await using var factory = new NotesApiFactory();
        var (passkey, _)  = await (await LoginAdmin(factory)).AddPasskey(passkey: new() { SignCount = 5 });
        passkey.SignCount = 7;
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(passkey)).StatusCode);

        // The copy didn't count the use above
        passkey.SignCount = 6;
        await (await factory.CreateApiClient().LoginWithPasskey(passkey)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);
    }

    [Fact]
    public async Task Login_OnANewDevice_IsNoticedLikeAnyOther()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        var (passkey, _) = await owner.AddPasskey();

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var device = factory.CreateApiClient();
        await device.LoginWithPasskey(passkey);
        Assert.Equal(NoticeKind.NewLogin, Assert.Single((await owner.Pull(0)).Notices).Kind);

        // The device is known from now on
        await owner.PostJson($"/api/Account/Notices/{(await owner.Pull(0)).Notices[0].Id}/Seen");
        await device.PostJson("/api/Auth/Logout");
        await device.LoginWithPasskey(passkey);
        Assert.Empty((await owner.Pull(0)).Notices);
    }

    [Fact]
    public async Task Login_TakesAnAnswerOnce_AndNotTooLate()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = await LoginAdmin(factory);
        var (passkey, _) = await admin.AddPasskey();

        var client  = factory.CreateApiClient();
        var options = await client.StartPasskeyLogin();
        var answer  = passkey.Answer(options);
        Assert.Equal(HttpStatusCode.OK, (await client.FinishPasskeyLogin(options, answer)).StatusCode);
        await (await client.FinishPasskeyLogin(options, answer)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);

        options = await client.StartPasskeyLogin();
        factory.Clock.Advance(TimeSpan.FromMinutes(10));
        await (await client.FinishPasskeyLogin(options, passkey.Answer(options))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);

        // The answer to another question, which someone may have got from the user
        var first  = await client.StartPasskeyLogin();
        var second = await client.StartPasskeyLogin();
        await (await client.FinishPasskeyLogin(first, passkey.Answer(second))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);
    }

    [Fact]
    public async Task Login_WithTheKindOfAWidget_Returns400()
    {
        await using var factory = new NotesApiFactory();
        var             client  = await LoginAdmin(factory);
        var (passkey, _) = await client.AddPasskey();
        var options = await client.StartPasskeyLogin();

        await (await client.FinishPasskeyLogin(options, passkey.Answer(options), kind: SessionKind.Device)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Notice_IsNotShownOnTheDevice_AlsoWithASessionFromBeforeThereWereNotices()
    {
        await using var factory = new NotesApiFactory();
        var             client  = await LoginAdmin(factory);
        await using (var db = factory.CreateDbContext())
        {
            await db.Sessions.ExecuteUpdateAsync(s => s.SetProperty(x => x.DeviceKnownSince, (DateTime?) null), Ct);
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await client.AddPasskey();

        Assert.Empty((await client.Pull(0)).Notices);
    }

    [Fact]
    public async Task Notice_IsShownOnTheOtherDevicesOnly()
    {
        await using var factory = new NotesApiFactory();
        var             older   = await LoginAdmin(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var client = factory.CreateApiClient();
        await client.Login("admin", "admin", SessionKind.App, "Pixel 7");
        await older.PostJson($"/api/Account/Notices/{(await older.Pull(0)).Notices[0].Id}/Seen");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var newer = await LoginAdmin(factory);
        await older.PostJson($"/api/Account/Notices/{(await older.Pull(0)).Notices[0].Id}/Seen");

        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await client.AddPasskey();
        Assert.Empty((await client.Pull(0)).Notices);
        var notice = Assert.Single((await newer.Pull(0)).Notices);
        Assert.Equal(NoticeKind.PasskeyAdded, notice.Kind);
        Assert.Equal("Pixel 7", notice.DeviceName);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, notice.At);

        // A device that came after the one that added it can't answer for the others, or a stranger's second device could hide it
        await (await newer.PostJson($"/api/Account/Notices/{notice.Id}/LogOut")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await newer.PostJson($"/api/Account/Notices/{notice.Id}/Seen");
        Assert.Equal(notice.Id, Assert.Single((await older.Pull(0)).Notices).Id);
        await older.PostJson($"/api/Account/Notices/{notice.Id}/Seen");
        Assert.Empty((await newer.Pull(0)).Notices);
    }

    [Fact]
    public async Task PasswordReset_DeletesThem_ButNotAChange()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = await LoginAdmin(factory);
        var (adminsPasskey, _) = await admin.AddPasskey();
        await admin.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");
        var (passkey, _) = await bob.AddPasskey(password: "bob-password");

        await bob.PutJson("/api/Account/Password",
                          new
                          {
                              currentPassword = "bob-password",
                              newPassword     = "bobs-new-password"
                          });

        Assert.Single((await bob.GetPasskeys()).Passkeys);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutJson("/api/Admin/Users/2/Password", new { newPassword = "reset-password" })).StatusCode);
        await (await factory.CreateApiClient().LoginWithPasskey(passkey)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.UnknownPasskey);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateApiClient().LoginWithPasskey(adminsPasskey)).StatusCode);
    }

    [Fact]
    public async Task Reauthenticate_NeedsNoPasswordAndNoCode()
    {
        await using var factory = new NotesApiFactory();
        var             client  = await LoginAdmin(factory);
        var (passkey, _) = await client.AddPasskey();
        await client.EnableTwoFactor(factory);

        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await (await client.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);
        Assert.Equal(HttpStatusCode.OK, (await client.ReauthenticateWithPasskey(passkey)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Admin/Users")).StatusCode);

        // But it doesn't replace the password
        await (await client.PutJson("/api/Account/Password",
                                    new
                                    {
                                        currentPassword = "",
                                        newPassword     = "a-new-password"
                                    })).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);

        await (await client.StartPasskeyRaw("")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPassword);
    }

    [Fact]
    public async Task Reauthenticate_RefusesOthers()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = await LoginAdmin(factory);
        var (passkey, _) = await admin.AddPasskey();
        await admin.CreateUser("bob", "bob-password");
        var bob = factory.CreateApiClient();
        await bob.Login("bob", "bob-password");
        var (bobsPasskey, _) = await bob.AddPasskey(password: "bob-password");
        factory.Clock.Advance(TimeSpan.FromMinutes(5));

        // Another user's passkey exists, so it isn't reported as unknown
        await (await admin.ReauthenticateWithPasskey(bobsPasskey)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidPasskey);

        // What was asked for a login, or in another session
        var login = await admin.StartPasskeyLogin();
        await (await admin.FinishPasskeyReauthentication(login, passkey.Answer(login))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);

        var options = await admin.StartPasskeyReauthentication();
        await (await bob.FinishPasskeyReauthentication(options, passkey.Answer(options))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);
        await (await admin.FinishPasskeyLogin(options, passkey.Answer(options))).AssertError(HttpStatusCode.BadRequest, ErrorCodes.PasskeyExpired);

        await (await admin.Get("/api/Admin/Users")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.ReauthenticationRequired);
        await (await factory.CreateApiClient().PostJson("/api/Auth/Reauthenticate/Options")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task TwoFactor_IsAskedForByDefault_WithTheSameAnswer()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        var (passkey, _) = await owner.AddPasskey();
        Assert.Null((await owner.GetPasskeys()).AsksForCode);
        await owner.EnableTwoFactor(factory);
        Assert.True((await owner.GetPasskeys()).AsksForCode);

        var client  = factory.CreateApiClient();
        var options = await client.StartPasskeyLogin();
        var answer  = passkey.Answer(options);
        await (await client.FinishPasskeyLogin(options, answer)).AssertError(HttpStatusCode.Forbidden, ErrorCodes.TwoFactorRequired);
        await (await client.FinishPasskeyLogin(options, answer, "123456")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);
        Assert.Equal(HttpStatusCode.OK, (await client.FinishPasskeyLogin(options, answer, GetNextCode(factory))).StatusCode);
    }

    [Fact]
    public async Task TwoFactor_WrongCodes_LockOut()
    {
        await using var factory = new NotesApiFactory();
        var             owner   = await LoginAdmin(factory);
        var (passkey, _) = await owner.AddPasskey();
        await factory.StoreTwoFactor();

        var client  = factory.CreateApiClient();
        var options = await client.StartPasskeyLogin();
        var answer  = passkey.Answer(options);
        for (var i = 0; i < 5; i++)
            await (await client.FinishPasskeyLogin(options, answer, "123456")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidTwoFactorCode);

        await (await client.FinishPasskeyLogin(options, answer, factory.GetTwoFactorCode())).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.TooManyFailedLogins);
    }
}