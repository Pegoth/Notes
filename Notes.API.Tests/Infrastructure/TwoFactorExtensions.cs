using System.Net;
using System.Security.Cryptography;
using Notes.API.Models.Responses.Account;
using Notes.API.Utils;

namespace Notes.API.Tests.Infrastructure;

public static class TwoFactorExtensions
{
    public const string Url = "/api/Account/TwoFactor";

    extension(HttpClient client)
    {
        public Task<HttpResponseMessage> LoginWithCode(string userName, string password, string? code)
            => client.PostJson("/api/Auth/Login",
                               new
                               {
                                   userName,
                                   password,
                                   code,
                                   kind = "Web"
                               });

        public Task<HttpResponseMessage> LoginAsAdminWithCode(string? code)
            => client.LoginWithCode(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, code);

        public Task<HttpResponseMessage> EnableTwoFactorRaw(string code, bool logOutOtherSessions = false)
            => client.PostJson(Url,
                               new
                               {
                                   code,
                                   logOutOtherSessions
                               });

        public Task<HttpResponseMessage> StartTwoFactor(string password = NotesApiFactory.AdminPassword)
            => client.PostJson($"{Url}/Setup", new { password });

        /// <summary>
        ///     Turns two-factor authentication on and returns the recovery codes. Uses up the current code.
        /// </summary>
        public async Task<string[]> EnableTwoFactor(NotesApiFactory factory, bool logOutOtherSessions = false, string password = NotesApiFactory.AdminPassword)
        {
            var setup = await client.StartTwoFactor(password);
            Assert.Equal(HttpStatusCode.OK, setup.StatusCode);

            var key      = (await setup.ReadJson<TwoFactorSetupResponse>()).Key;
            var response = await client.EnableTwoFactorRaw(Totp.GetCode(FromBase32(key), Totp.GetStep(factory.Clock.GetUtcNow())), logOutOtherSessions);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.ReadJson<RecoveryCodesResponse>()).RecoveryCodes;
        }
    }

    extension(NotesApiFactory factory)
    {
        /// <summary>
        ///     Turns two-factor authentication on for the admin without requests, for tests that would go over the limit of 10 logins a minute.
        /// </summary>
        public async Task StoreTwoFactor()
        {
            await using var db = factory.CreateDbContext();
            db.TwoFactors.Add(new()
            {
                UserId    = 1,
                Secret    = RandomNumberGenerator.GetBytes(Totp.SecretBytes),
                EnabledAt = factory.Clock.GetUtcNow().UtcDateTime
            });

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        /// <summary>
        ///     The code that the authenticator app of the only user with two-factor authentication shows, some steps of 30 seconds from now.
        /// </summary>
        public string GetTwoFactorCode(int steps = 0)
        {
            using var db = factory.CreateDbContext();
            return Totp.GetCode(db.TwoFactors.Single().Secret, Totp.GetStep(factory.Clock.GetUtcNow()) + steps);
        }
    }

    /// <summary>
    ///     What an authenticator app does with the key.
    /// </summary>
    public static byte[] FromBase32(string key)
    {
        var bits = string.Concat(key.Select(c => Convert.ToString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c), 2).PadLeft(5, '0')));
        return Enumerable.Range(0, bits.Length / 8)
                         .Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2))
                         .ToArray();
    }
}