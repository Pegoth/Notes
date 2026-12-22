using System.Net;
using Notes.API.Models.Responses.Account;
using Notes.API.Models.Responses.Account.Sub;
using Notes.API.Models.Responses.Auth;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests.Infrastructure;

public static class PasskeyExtensions
{
    public const string Url = "/api/Account/Passkeys";

    extension(HttpClient client)
    {
        public Task<PasskeysResponse> GetPasskeys()
            => client.GetJson<PasskeysResponse>(Url);

        public Task<HttpResponseMessage> StartPasskeyRaw(string password = NotesApiFactory.AdminPassword, string? code = null)
            => client.PostJson($"{Url}/Options",
                               new
                               {
                                   password,
                                   code
                               });

        /// <summary>
        ///     Starts adding a passkey, which takes the password and with two-factor authentication a code.
        /// </summary>
        public async Task<PasskeyOptionsResponse> StartPasskey(string password = NotesApiFactory.AdminPassword, string? code = null)
        {
            var response = await client.StartPasskeyRaw(password, code);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<PasskeyOptionsResponse>();
        }

        public Task<HttpResponseMessage> AddPasskeyRaw(PasskeyOptionsResponse options, string credential, string name = "Phone")
            => client.PostJson(Url,
                               new
                               {
                                   passkey = new
                                   {
                                       options.Id,
                                       credential
                                   },
                                   name
                               });

        /// <summary>
        ///     Adds a passkey to the client's user.
        /// </summary>
        public async Task<(TestPasskey Passkey, PasskeyData Data)> AddPasskey(string name = "Phone", string password = NotesApiFactory.AdminPassword, string? code = null, TestPasskey? passkey = null)
        {
            passkey ??= new();
            var options  = await client.StartPasskey(password, code);
            var response = await client.AddPasskeyRaw(options, passkey.Create(options), name);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (passkey, await response.ReadJson<PasskeyData>());
        }

        /// <summary>
        ///     Starts a login with a passkey.
        /// </summary>
        public async Task<PasskeyOptionsResponse> StartPasskeyLogin()
        {
            var response = await client.PostJson("/api/Auth/Passkey/Options");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<PasskeyOptionsResponse>();
        }

        public Task<HttpResponseMessage> FinishPasskeyLogin(PasskeyOptionsResponse options, string credential, string? code = null, SessionKind kind = SessionKind.Web)
            => client.PostJson("/api/Auth/Passkey",
                               new
                               {
                                   passkey = new
                                   {
                                       options.Id,
                                       credential
                                   },
                                   code,
                                   kind
                               });

        public async Task<HttpResponseMessage> LoginWithPasskey(TestPasskey passkey, string? code = null)
        {
            var options = await client.StartPasskeyLogin();
            return await client.FinishPasskeyLogin(options, passkey.Answer(options), code);
        }

        public async Task<PasskeyOptionsResponse> StartPasskeyReauthentication()
        {
            var response = await client.PostJson("/api/Auth/Reauthenticate/Options");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<PasskeyOptionsResponse>();
        }

        public Task<HttpResponseMessage> FinishPasskeyReauthentication(PasskeyOptionsResponse options, string credential)
            => client.PostJson("/api/Auth/Reauthenticate",
                               new
                               {
                                   passkey = new
                                   {
                                       options.Id,
                                       credential
                                   }
                               });

        public async Task<HttpResponseMessage> ReauthenticateWithPasskey(TestPasskey passkey)
        {
            var options = await client.StartPasskeyReauthentication();
            return await client.FinishPasskeyReauthentication(options, passkey.Answer(options));
        }

        public Task<HttpResponseMessage> SetAskForCode(bool askForCode, string code, string password = NotesApiFactory.AdminPassword)
            => client.PutJson($"{Url}/AskForCode",
                              new
                              {
                                  password,
                                  code,
                                  askForCode
                              });
    }
}