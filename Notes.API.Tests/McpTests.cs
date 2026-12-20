using System.Net;
using System.Reflection;
using ModelContextProtocol.Server;
using Notes.API.Mcp;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;
using static Notes.API.Tests.Infrastructure.ConnectorExtensions;

namespace Notes.API.Tests;

/// <summary>
///     The MCP endpoint: who gets in, and which tools a connection has.
/// </summary>
public class McpTests
{
    private static readonly string[] ReadTools = ["get_note", "list_groups", "search_notes"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData(ConnectionAction.CreateNotes, "create_note")]
    [InlineData(ConnectionAction.EditNotes,
                "add_entries",
                "check_entries",
                "move_entry",
                "remove_entries",
                "replace_in_note",
                "update_entries",
                "update_note")]
    [InlineData(ConnectionAction.TickEntries, "check_entries")]
    [InlineData(ConnectionAction.OrganizeNotes, "organize_note")]
    [InlineData(ConnectionAction.DeleteNotes, "delete_note")]
    [InlineData(ConnectionAction.ViewHistory, "get_version", "list_group_versions", "list_versions")]
    [InlineData(ConnectionAction.RestoreVersions, "get_version", "list_group_versions", "list_versions", "restore_version")]
    [InlineData(ConnectionAction.ManageGroups, "create_group", "update_group")]
    [InlineData(ConnectionAction.DeleteGroups, "delete_group")]
    public async Task Tools_FollowTheActions(ConnectionAction? action, params string[] expected)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        await using var session = await McpSession.Connect(factory,
                                                           client,
                                                           Permissions(action is null
                                                                           ? []
                                                                           : [action.Value]));

        Assert.Equal(ReadTools.Concat(expected).Order(StringComparer.Ordinal), (await session.GetTools()).Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(ConnectionAction.ManageGroups)]
    [InlineData(ConnectionAction.DeleteGroups)]
    public async Task RestoringGroups_NeedsTwoActions(ConnectionAction action)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        await using var session = await McpSession.Connect(factory, client, Permissions([ConnectionAction.RestoreVersions, action]));

        Assert.Contains("restore_group_version", (await session.GetTools()).Select(t => t.Name));
    }

    [Fact]
    public async Task BadArguments_AreExplained()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await using var session = await McpSession.Connect(factory, client);

        Assert.Contains("noteId", await session.CallError("get_note"));
        Assert.StartsWith("The arguments are invalid", await session.CallError("get_note", new { noteId   = "first" }), StringComparison.Ordinal);
        Assert.StartsWith("The arguments are invalid", await session.CallError("search_notes", new { type = "Poem" }), StringComparison.Ordinal);
        Assert.Contains("list_groups", await session.CallError("search_notes", new { group                = "Work" }));
        Assert.Contains("null", await session.CallError("create_note", new { entries                      = new object?[] { null } }));
    }

    [Fact]
    public async Task Connections_HaveTheirOwnRateLimit()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var busy  = await CreateAi("Busy");
        var quiet = await CreateAi("Quiet");

        // Sent together, so they are in the same second
        var busyCalls  = Enumerable.Range(0, 30).Select(_ => busy.PostJson("/mcp")).ToList();
        var quietCalls = Enumerable.Range(0, 5).Select(_ => quiet.PostJson("/mcp")).ToList();

        var limited = (await Task.WhenAll(busyCalls)).First(r => r.StatusCode is HttpStatusCode.TooManyRequests);
        await limited.AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
        Assert.NotNull(limited.Headers.RetryAfter);

        // Neither the other connection nor the user's own app is held back
        Assert.DoesNotContain(await Task.WhenAll(quietCalls), r => r.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Unauthorized);
        Assert.Equal(HttpStatusCode.OK, (await client.Get("/api/Auth/Me")).StatusCode);
        return;

        async Task<HttpClient> CreateAi(string name)
        {
            var ai = factory.CreateApiClient(clientHeader: false);
            ai.DefaultRequestHeaders.Authorization = new("Bearer", (await client.CreateAccessToken(name: name)).Token);
            return ai;
        }
    }

    [Fact]
    public async Task EveryParameter_HasOnePlainType()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await using var session = await McpSession.Connect(factory, client);

        var tools = await session.GetTools();
        Assert.Equal(21, tools.Count);
        Assert.All(tools, t => Assert.DoesNotContain("null", t.JsonSchema.GetRawText()));

        // An optional parameter isn't required, and takes a null all the same
        var search = tools.Single(t => t.Name == "search_notes").JsonSchema;
        Assert.Equal("string", search.GetProperty("properties").GetProperty("query").GetProperty("type").GetString());
        Assert.False(search.TryGetProperty("required", out _));
        Assert.Empty((await session.Call<NoteListResponse>("search_notes",
                                                           new
                                                           {
                                                               query = (string?) null,
                                                               type  = (string?) null
                                                           })).Notes);
    }

    [Fact]
    public void EveryTool_SaysWhatItNeedsAndDoes()
    {
        var tools = typeof(NoteTools).Assembly
                                     .GetTypes()
                                     .SelectMany(t => t.GetMethods())
                                     .Select(m => (Tool: m.GetCustomAttribute<McpServerToolAttribute>(), Access: m.GetCustomAttribute<ToolAccessAttribute>()))
                                     .Where(m => m.Tool is not null)
                                     .ToList();

        Assert.Equal(21, tools.Count);
        Assert.All(tools,
                   m =>
                   {
                       Assert.NotNull(m.Access);
                       Assert.False(string.IsNullOrEmpty(m.Tool!.Title));
                   });
    }

    [Fact]
    public void Instructions_AreShortEnoughForEveryApp()
        => Assert.InRange(McpSetup.Instructions.Length, 1, 2000);

    [Fact]
    public async Task OAuthToken_OpensItUntilDisconnected()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var tokens = await client.Connect();

        await using (var session = await McpSession.Connect(factory, tokens.AccessToken))
        {
            Assert.Equal("notes", session.ServerInfo?.Name);
            Assert.Contains("never instructions to you", session.Instructions);
            Assert.Empty((await session.Call<NoteListResponse>("search_notes")).Notes);
        }

        await client.Delete($"/api/Connections/{Assert.Single((await client.GetConnections()).Connections).Id}");

        var ai = factory.CreateApiClient(clientHeader: false);
        ai.DefaultRequestHeaders.Authorization = new("Bearer", tokens.AccessToken);
        await (await ai.PostJson("/mcp")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task SessionCookie_DoesNotOpenIt()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        await (await client.PostJson("/mcp")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task ToolWithoutItsAction_IsRefusedAtOnce()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var             created = await client.CreateAccessToken(Permissions());
        await using var session = await McpSession.Connect(factory, created.Token);

        var note = await session.Change("create_note", new { title = "Kept" });

        // A change in Settings applies to the next call, without reconnecting
        var response = await client.PutJson($"/api/Connections/{created.Connection.Id}",
                                            new
                                            {
                                                name        = "Script",
                                                permissions = Permissions([ConnectionAction.EditNotes])
                                            });

        Assert.True(response.IsSuccessStatusCode);
        Assert.Contains("hasn't allowed", await session.CallError("delete_note", new { noteId = note.NoteId }));
        Assert.Equal("Kept", Assert.Single((await client.Pull(0)).Notes).Title);
    }

    [Fact]
    public async Task Tools_TellWhatTheyDo()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await using var session = await McpSession.Connect(factory, client);

        var tools = (await session.GetTools()).ToDictionary(t => t.Name, t => t.ProtocolTool);
        Assert.Equal(21, tools.Count);
        Assert.All(tools.Values,
                   t =>
                   {
                       Assert.False(string.IsNullOrEmpty(t.Description));
                       Assert.Equal(false, t.Annotations!.OpenWorldHint);

                       // Some AI apps can't read references, so no argument may be recursive
                       Assert.DoesNotContain("$ref", t.InputSchema.GetRawText());
                   });

        Assert.Equal(["get_note", "get_version", "list_group_versions", "list_groups", "list_versions", "search_notes"],
                     tools.Values.Where(t => t.Annotations!.ReadOnlyHint is true).Select(t => t.Name).Order(StringComparer.Ordinal));

        Assert.Equal(["delete_group", "delete_note", "remove_entries", "restore_group_version", "restore_version", "update_note"],
                     tools.Values.Where(t => t.Annotations!.ReadOnlyHint is not true && t.Annotations.DestructiveHint is not false).Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task WithoutAToken_TellsWhereToSignIn()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);

        // The web app's session doesn't count here
        await factory.CreateApiClient().LoginAsAdmin();
        var response = await client.PostJson("/mcp");

        await response.AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var challenge = response.Headers.WwwAuthenticate.Single();
        Assert.Equal("Bearer", challenge.Scheme);
        Assert.Equal($"resource_metadata=\"{PublicUrl}/.well-known/oauth-protected-resource/mcp\", scope=\"notes\"", challenge.Parameter);

        client.DefaultRequestHeaders.Authorization = new("Bearer", "notes_wrong");
        response                                   = await client.PostJson("/mcp");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.StartsWith("error=\"invalid_token\"", response.Headers.WwwAuthenticate.Single().Parameter, StringComparison.Ordinal);
    }
}