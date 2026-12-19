using System.Net;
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

        /// <summary>
        ///     Turns two-factor authentication on and returns the recovery codes. The client must hold a fresh session. Uses up the current code.
        /// </summary>
        public async Task<string[]> EnableTwoFactor(NotesApiFactory factory, bool logOutOtherSessions = false)
        {
            var setup = await client.PostJson($"{Url}/Setup");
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