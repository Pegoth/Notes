using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Notes.API.Models.Requests.Connections.Sub;
using Notes.API.Models.Responses.Mcp;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     An AI app: the MCP SDK's own client, connected to the API with a token.
/// </summary>
public sealed class McpSession : IAsyncDisposable
{
    private readonly McpClient _client;

    private McpSession(McpClient client)
        => _client = client;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public string? Instructions => _client.ServerInstructions;

    public Implementation? ServerInfo => _client.ServerInfo;

    public ValueTask DisposeAsync()
        => _client.DisposeAsync();

    /// <summary>
    ///     Connects with a token from Settings or from the OAuth sign-in.
    /// </summary>
    public static async Task<McpSession> Connect(NotesApiFactory factory, string token)
    {
        var http = new HttpClient(new RateLimitHandler(factory.Server.CreateHandler()));
        var transport = new HttpClientTransport(new()
                                                {
                                                    Endpoint          = new("https://localhost/mcp"),
                                                    TransportMode     = HttpTransportMode.StreamableHttp,
                                                    AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" }
                                                },
                                                http,
                                                null,
                                                true);

        return new(await McpClient.CreateAsync(transport, cancellationToken: Ct));
    }

    /// <summary>
    ///     Creates an access token with the permissions and connects with it.
    /// </summary>
    /// <param name="factory">The API.</param>
    /// <param name="client">The signed-in user. Its password must be fresh.</param>
    /// <param name="permissions">Everything, unless told otherwise.</param>
    /// <param name="name">The connection's name.</param>
    public static async Task<McpSession> Connect(NotesApiFactory factory, HttpClient client, ConnectionPermissionsData? permissions = null, string name = "Script")
        => await Connect(factory, (await client.CreateAccessToken(permissions, name)).Token);

    public async Task<IList<McpClientTool>> GetTools()
        => await _client.ListToolsAsync(cancellationToken: Ct);

    /// <summary>
    ///     Calls a tool with the properties of an anonymous object.
    /// </summary>
    public async Task<CallToolResult> CallRaw(string tool, object? arguments = null)
        => await _client.CallToolAsync(tool,
                                       JsonSerializer.SerializeToElement(arguments ?? new {}, TestExtensions.Json)
                                                     .EnumerateObject()
                                                     .ToDictionary(p => p.Name, object? (p) => p.Value),
                                       cancellationToken: Ct);

    public async Task<T> Call<T>(string tool, object? arguments = null)
    {
        var result = await CallRaw(tool, arguments);
        var text   = GetText(result);
        Assert.False(result.IsError is true, text);
        return JsonSerializer.Deserialize<T>(text, TestExtensions.Json)!;
    }

    /// <summary>
    ///     Calls a tool that changes a note.
    /// </summary>
    public Task<NoteChangedResponse> Change(string tool, object arguments)
        => Call<NoteChangedResponse>(tool, arguments);

    /// <summary>
    ///     Calls a tool that must fail, and returns what it tells the AI.
    /// </summary>
    public async Task<string> CallError(string tool, object? arguments = null)
    {
        var result = await CallRaw(tool, arguments);
        var text   = GetText(result);
        Assert.True(result.IsError is true, $"{tool} should have failed: {text}");
        return text;
    }

    private static string GetText(CallToolResult result)
        => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    /// <summary>
    ///     Waits when a test calls faster than the server allows, as an AI app would.
    /// </summary>
    private sealed class RateLimitHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Read before the first attempt, so it can be sent again
            if (request.Content is not null)
                await request.Content.LoadIntoBufferAsync(cancellationToken);

            while (true)
            {
                var response = await base.SendAsync(request, cancellationToken);
                if (response.StatusCode is not HttpStatusCode.TooManyRequests)
                    return response;

                response.Dispose();
                await Task.Delay(250, cancellationToken);
            }
        }
    }
}
