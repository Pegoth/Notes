using System.Net;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Auth;
using Notes.API.Models.Responses.History;
using Notes.API.Models.Responses.Sync;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests.Infrastructure;

public static class TestExtensions
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    extension(HttpClient client)
    {
        public Task<HttpResponseMessage> PostJson(string url, object? body = null)
            => client.PostAsJsonAsync(url, body ?? new {}, Json, Ct);

        public Task<HttpResponseMessage> PutJson(string url, object body)
            => client.PutAsJsonAsync(url, body, Json, Ct);

        public Task<HttpResponseMessage> PatchJson(string url, object body)
            => client.PatchAsJsonAsync(url, body, Json, Ct);

        public Task<HttpResponseMessage> Get(string url)
            => client.GetAsync(url, Ct);

        public Task<HttpResponseMessage> Delete(string url)
            => client.DeleteAsync(url, Ct);

        public Task<T> GetJson<T>(string url)
            => client.GetFromJsonAsync<T>(url, Json, Ct)!;

        public Task<HttpResponseMessage> LoginRaw(string userName, string password, SessionKind kind = SessionKind.Web, string? deviceName = null)
            => client.PostJson("/api/Auth/Login",
                               new
                               {
                                   userName,
                                   password,
                                   kind,
                                   deviceName
                               });

        /// <summary>
        ///     Logs in and returns the session token from the cookie.
        /// </summary>
        public async Task<(MeResponse Me, string Token)> Login(string userName, string password, SessionKind kind = SessionKind.Web, string? deviceName = null)
        {
            var response = await client.LoginRaw(userName, password, kind, deviceName);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var me    = await response.ReadJson<MeResponse>();
            var token = response.GetSessionCookie() ?? throw new InvalidOperationException("The login set no session cookie.");
            return (me, token);
        }

        public Task<(MeResponse Me, string Token)> LoginAsAdmin(SessionKind kind = SessionKind.Web)
            => client.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, kind);

        /// <summary>
        ///     Creates a non-admin user through the admin API. The client must hold a fresh admin session.
        /// </summary>
        public async Task CreateUser(string userName, string password)
        {
            var response = await client.PostJson("/api/Admin/Users",
                                                 new
                                                 {
                                                     userName,
                                                     password,
                                                     isAdmin = false
                                                 });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        public Task<HttpResponseMessage> PushRaw(object[]? groups = null, object[]? notes = null, object[]? dashboards = null)
            => client.PostJson("/api/Sync",
                               new
                               {
                                   groups     = groups ?? [],
                                   notes      = notes ?? [],
                                   dashboards = dashboards ?? []
                               });

        /// <summary>
        ///     Pushes a hand-written JSON body, for malformed requests.
        /// </summary>
        public Task<HttpResponseMessage> PushJson(string json)
            => client.PostAsync("/api/Sync", new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json), Ct);

        public async Task<SyncPushResponse> Push(object[]? groups = null, object[]? notes = null, object[]? dashboards = null)
        {
            var response = await client.PushRaw(groups, notes, dashboards);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<SyncPushResponse>();
        }

        public Task<SyncPullResponse> Pull(long since)
            => client.GetJson<SyncPullResponse>($"/api/Sync?since={since}");

        public Task<HistoryPullResponse> PullHistory(long since = 0)
            => client.GetJson<HistoryPullResponse>($"/api/History?since={since}");

        public Task<HistoryPullResponse> PullOlderHistory(long before)
            => client.GetJson<HistoryPullResponse>($"/api/History?before={before}");
    }

    extension(HttpResponseMessage response)
    {
        public async Task<T> ReadJson<T>()
            => (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;

        public async Task<string?> ReadErrorCode()
            => (await response.Content.ReadFromJsonAsync<ErrorResponse>(Json, Ct))?.Code;

        /// <summary>
        ///     The raw Set-Cookie header for the session cookie, or null.
        /// </summary>
        public string? GetSessionSetCookie()
            => response.Headers.TryGetValues("Set-Cookie", out var values)
                   ? values.FirstOrDefault(v => v.StartsWith($"{NotesApiFactory.CookieName}=", StringComparison.Ordinal))
                   : null;

        /// <summary>
        ///     The value of the session cookie set by the response, or null.
        /// </summary>
        public string? GetSessionCookie()
        {
            var header = response.GetSessionSetCookie();
            if (header is null)
                return null;

            var value = header[(NotesApiFactory.CookieName.Length + 1)..].Split(';')[0];
            return value.Length == 0
                       ? null
                       : value;
        }

        public async Task AssertError(HttpStatusCode statusCode, string code)
        {
            Assert.Equal(statusCode, response.StatusCode);
            Assert.Equal(code, await response.ReadErrorCode());
        }
    }
}