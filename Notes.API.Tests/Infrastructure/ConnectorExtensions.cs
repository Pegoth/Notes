using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.WebUtilities;
using Notes.API.Models.Requests.Connections.Sub;
using Notes.API.Models.Responses.Connections;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     The tokens from the OAuth token endpoint.
/// </summary>
public sealed record OAuthTokens(string AccessToken, string RefreshToken, int ExpiresIn, string Scope);

/// <summary>
///     Plays the AI app and the consent page of the OAuth sign-in.
/// </summary>
public static class ConnectorExtensions
{
    public const string ClaudeId       = "claude";
    public const string ClaudeRedirect = "https://claude.ai/api/mcp/auth_callback";
    public const string PublicUrl      = "http://localhost:9853";
    public const string McpUrl         = PublicUrl + "/mcp";
    public const string Verifier       = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    public const string State          = "state-1";

    public static string Challenge { get; } = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Everything on every group, unless told otherwise.
    /// </summary>
    public static ConnectionPermissionsData Permissions
    (
        ConnectionAction[]?                    actions     = null,
        GroupAccess                            otherGroups = GroupAccess.Full,
        GroupAccess                            ungrouped   = GroupAccess.Full,
        params (Guid Id, GroupAccess Access)[] groups
    )
        => new()
        {
            Actions     = actions ?? Enum.GetValues<ConnectionAction>(),
            OtherGroups = otherGroups,
            Ungrouped   = ungrouped,
            Groups = groups.Select(g => new ConnectionGroupData
                            {
                                GroupId = g.Id,
                                Access  = g.Access
                            })
                           .ToArray()
        };

    /// <summary>
    ///     The address an AI app opens in the browser. A null value leaves the parameter out.
    /// </summary>
    public static string AuthorizeUrl
    (
        string                                 clientId    = ClaudeId,
        string                                 redirectUri = ClaudeRedirect,
        params (string Name, string? Value)[] changes
    )
    {
        var parameters = new Dictionary<string, string?>
        {
            ["response_type"]         = "code",
            ["client_id"]             = clientId,
            ["redirect_uri"]          = redirectUri,
            ["code_challenge"]        = Challenge,
            ["code_challenge_method"] = "S256",
            ["state"]                 = State,
            ["scope"]                 = "notes",
            ["resource"]              = McpUrl
        };

        foreach (var (name, value) in changes)
            parameters[name] = value;

        var query = new QueryBuilder();
        foreach (var (name, value) in parameters)
            if (value is not null)
                query.Add(name, value);

        return "/api/OAuth/Authorize" + query.ToQueryString();
    }

    extension(HttpClient client)
    {
        public Task<HttpResponseMessage> ApproveRaw
        (
            ConnectionPermissionsData? permissions   = null,
            string                     name          = "Claude",
            string                     clientId      = ClaudeId,
            string                     redirectUri   = ClaudeRedirect,
            string?                    codeChallenge = null
        )
            => client.PostJson("/api/Connections/Approve",
                               new
                               {
                                   clientId,
                                   redirectUri,
                                   codeChallenge = codeChallenge ?? Challenge,
                                   name,
                                   permissions = permissions ?? Permissions()
                               });

        public async Task<string> Approve(ConnectionPermissionsData? permissions = null, string name = "Claude", string clientId = ClaudeId, string redirectUri = ClaudeRedirect)
        {
            var response = await client.ApproveRaw(permissions, name, clientId, redirectUri);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.ReadJson<ConnectionApproveResponse>()).Ticket;
        }

        /// <summary>
        ///     Approves as the signed-in user and returns the code that the AI app gets.
        /// </summary>
        public async Task<string> GetCode(ConnectionPermissionsData? permissions = null, string name = "Claude", string clientId = ClaudeId, string redirectUri = ClaudeRedirect)
        {
            var ticket   = await client.Approve(permissions, name, clientId, redirectUri);
            var response = await client.Get(AuthorizeUrl(clientId, redirectUri, ("ticket", ticket)));
            var query    = response.ReadRedirect(redirectUri);
            Assert.Equal(State, query["state"]);
            Assert.Equal(PublicUrl + "/", query["iss"]);
            return query["code"];
        }

        /// <summary>
        ///     The whole sign-in.
        /// </summary>
        public async Task<OAuthTokens> Connect(ConnectionPermissionsData? permissions = null, string name = "Claude", string clientId = ClaudeId, string redirectUri = ClaudeRedirect)
            => await (await client.ExchangeRaw(await client.GetCode(permissions, name, clientId, redirectUri), clientId, redirectUri)).ReadTokens();

        public Task<HttpResponseMessage> TokenRaw(params (string Name, string? Value)[] parameters)
            => client.PostAsync("/api/OAuth/Token",
                                new FormUrlEncodedContent(parameters.Where(p => p.Value is not null).Select(p => KeyValuePair.Create(p.Name, p.Value!))),
                                Ct);

        public Task<HttpResponseMessage> ExchangeRaw(string code, string clientId = ClaudeId, string redirectUri = ClaudeRedirect, string verifier = Verifier, string? secret = null)
            => client.TokenRaw(("grant_type", "authorization_code"),
                               ("code", code),
                               ("client_id", clientId),
                               ("client_secret", secret),
                               ("redirect_uri", redirectUri),
                               ("code_verifier", verifier),
                               ("resource", McpUrl));

        public Task<HttpResponseMessage> RefreshRaw(string refreshToken, string clientId = ClaudeId)
            => client.TokenRaw(("grant_type", "refresh_token"), ("refresh_token", refreshToken), ("client_id", clientId), ("resource", McpUrl));

        /// <summary>
        ///     Creates an access token in Settings and returns it.
        /// </summary>
        public async Task<AccessTokenCreateResponse> CreateAccessToken(ConnectionPermissionsData? permissions = null, string name = "Script")
        {
            var response = await client.PostJson("/api/Connections/Token",
                                                 new
                                                 {
                                                     name,
                                                     permissions = permissions ?? Permissions()
                                                 });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<AccessTokenCreateResponse>();
        }

        public Task<ConnectionsResponse> GetConnections()
            => client.GetJson<ConnectionsResponse>("/api/Connections");
    }

    extension(HttpResponseMessage response)
    {
        /// <summary>
        ///     Checks that the response sends the browser to the address, and returns the query it adds.
        /// </summary>
        public Dictionary<string, string> ReadRedirect(string address)
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

            var location = response.Headers.Location!.OriginalString;
            Assert.Equal(address, location.Split('?')[0]);
            return QueryHelpers.ParseQuery(location[address.Length..]).ToDictionary(p => p.Key, p => p.Value.ToString());
        }

        public async Task<OAuthTokens> ReadTokens()
        {
            var body = await response.ReadJson<JsonElement>();
            Assert.True(response.StatusCode == HttpStatusCode.OK, body.ToString());
            Assert.Equal("Bearer", body.GetProperty("token_type").GetString());
            return new(body.GetProperty("access_token").GetString()!,
                       body.GetProperty("refresh_token").GetString()!,
                       body.GetProperty("expires_in").GetInt32(),
                       body.GetProperty("scope").GetString()!);
        }

        /// <summary>
        ///     Checks an error of the token endpoint, whose format OAuth sets.
        /// </summary>
        public async Task AssertOAuthError(string error)
        {
            var body = await response.ReadJson<JsonElement>();
            Assert.Equal(error, body.GetProperty("error").GetString());
            Assert.False(response.IsSuccessStatusCode);
        }
    }
}
