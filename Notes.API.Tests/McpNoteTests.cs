using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Authentication;
using Notes.API.Models.Connections;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Services;
using Notes.API.Tests.Infrastructure;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     What the MCP tools do with notes and entries, with every permission.
/// </summary>
public class McpNoteTests
{
    private static async Task<NoteData> GetNote(HttpClient client, Guid id)
        => (await client.Pull(0)).Notes.Single(n => n.Id == id);

    private static string[] GetTexts(IEnumerable<ChecklistItemData> items)
        => items.Select(i => i.Text).ToArray();

    /// <summary>
    ///     The live titles in the app's order.
    /// </summary>
    private static async Task<string[]> GetTitles(HttpClient client)
        => (await client.Pull(0)).Notes
                                 .OrderByDescending(n => n.Pinned)
                                 .ThenBy(n => n.SortKey, StringComparer.Ordinal)
                                 .ThenBy(n => n.Id)
                                 .Select(n => n.Title)
                                 .ToArray();

    /// <summary>
    ///     Another device saves the note right between a tool's read and its write.
    /// </summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task Edit_StartsAgainWhenTheNoteChanged(int conflicts, bool succeeds)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             userId  = (await client.LoginAsAdmin()).Me.UserId;
        var             id      = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(id, text: "0")]);
        var connection = (await client.CreateAccessToken()).Connection;
        var revision   = (await client.Pull(0)).Cursor;

        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity([new(SessionClaims.UserId, $"{userId}"), new(SessionClaims.SessionId, $"{connection.Id}")])) };

        var attempts = 0;
        var edit = scope.ServiceProvider
                        .GetRequiredService<ConnectorStore>()
                        .EditNote(id,
                                  async change =>
                                  {
                                      if (++attempts <= conflicts)
                                          await client.Push(notes: [Changes.Note(id, change.BaseRevision, text: $"{attempts}")]);

                                      change.Text += " AI";
                                  },
                                  TestContext.Current.CancellationToken);

        if (succeeds)
            await edit;
        else
            await Assert.ThrowsAsync<ConnectorException>(() => edit);

        // The edit is on top of the last one, with a revision of its own
        var note = await GetNote(client, id);
        Assert.Equal(succeeds
                         ? $"{conflicts} AI"
                         : $"{conflicts}",
                     note.Text);

        Assert.Equal(revision
                   + conflicts
                   + (succeeds
                          ? 1
                          : 0),
                     note.Revision);

        Assert.Equal(note.Revision, (await client.Pull(0)).Cursor);
    }

    [Fact]
    public async Task ChangesAtTheSameTime_AllStay()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var list = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Checklist(list, [])]);

        // At most 3 tries each, so 3 at a time always get through
        var sessions = await Task.WhenAll(Enumerable.Range(0, 3).Select(i => McpSession.Connect(factory, client, name: $"AI {i}")));
        for (var round = 0; round < 3; round++)
            await Task.WhenAll(sessions.Select((s, i) => s.Change("add_entries",
                                                                  new
                                                                  {
                                                                      noteId  = list,
                                                                      entries = new[] { new { text = $"{round}{i}" } }
                                                                  })));

        Assert.Equal(9, GetTexts((await GetNote(client, list)).Items!).Distinct().Count());
        foreach (var session in sessions)
            await session.DisposeAsync();
    }

    [Fact]
    public async Task Check_TicksTheSubEntriesToo()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var list = Guid.CreateVersion7();
        var a    = Guid.CreateVersion7();
        var a1   = Guid.CreateVersion7();
        var b    = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Checklist(list, [Changes.Item(a, "A", collapsed: true, children: Changes.Item(a1, "A1")), Changes.Item(b, "B")])]);
        await using var session = await McpSession.Connect(factory, client, ConnectorExtensions.Permissions([ConnectionAction.TickEntries]));

        await session.Change("check_entries",
                             new
                             {
                                 noteId   = list,
                                 entryIds = new[] { a }
                             });

        var items = (await GetNote(client, list)).Items!;
        Assert.Equal((true, true, false), (items[0].Checked, items[0].Children[0].Checked, items[1].Checked));
        Assert.True(items[0].Collapsed);

        await session.Change("check_entries",
                             new
                             {
                                 noteId    = list,
                                 entryIds  = new[] { a1 },
                                 isChecked = false
                             });

        items = (await GetNote(client, list)).Items!;
        Assert.Equal((true, false), (items[0].Checked, items[0].Children[0].Checked));
    }

    [Fact]
    public async Task Create_GoesToTheTopAndIntoHistory()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var group = Guid.CreateVersion7();
        await client.Push([Changes.Group(group, "Work")],
        [
            Changes.Note(Guid.CreateVersion7(), title: "Pinned", sortKey: "a0", pinned: true), Changes.Note(Guid.CreateVersion7(), title: "First", sortKey: "a1"), Changes.Note(Guid.CreateVersion7(), title: "Second", sortKey: "a2")
        ]);

        var             cursor  = (await client.Pull(0)).Cursor;
        await using var session = await McpSession.Connect(factory, client, name: "Claude");

        var text = await session.Change("create_note",
                                        new
                                        {
                                            title = " Two\r\nlines ",
                                            text  = "A\r\nB",
                                            group = group.ToString()
                                        });

        var list = await session.Change("create_note",
                                        new
                                        {
                                            title = "List",
                                            entries = new object[]
                                            {
                                                new { text = "A" },
                                                new
                                                {
                                                    text     = "A1",
                                                    depth    = 1,
                                                    @checked = true
                                                },
                                                new
                                                {
                                                    text  = "A1a",
                                                    depth = 2
                                                },
                                                new
                                                {
                                                    text  = "A2",
                                                    depth = 1
                                                },
                                                new { text = "B" }
                                            }
                                        });

        Assert.Equal(["Pinned", "List", "Two lines", "First", "Second"], await GetTitles(client));

        // Other devices get them with their next sync
        var pulled = (await client.Pull(cursor)).Notes;
        Assert.Equal([text.NoteId, list.NoteId], pulled.Select(n => n.Id));
        Assert.Equal((group, "A\nB", text.Revision), (pulled[0].GroupId, pulled[0].Text, (long?) pulled[0].Revision));
        Assert.Equal(["A", "B"], GetTexts(pulled[1].Items!));
        Assert.Equal(["A1", "A2"], GetTexts(pulled[1].Items![0].Children));
        Assert.Equal(["A1a"], GetTexts(pulled[1].Items![0].Children[0].Children));
        Assert.True(pulled[1].Items![0].Children[0].Checked);
        Assert.Equal(list.EntryIds![2], pulled[1].Items![0].Children[0].Children[0].Id);

        // Both notes are in one version of the connection
        var history = await client.PullHistory();
        Assert.Equal((SessionKind.Connector, "Claude", 2), (history.Versions[0].SessionKind, history.Versions[0].DeviceName, history.Versions[0].NoteCount));
        Assert.Equal([VersionChangeKind.Created, VersionChangeKind.Created], history.Notes.Where(c => c.VersionId == history.Versions[0].Id).Select(c => c.Kind));
    }

    [Fact]
    public async Task Create_RefusesWhatTheAppWould()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await using var session = await McpSession.Connect(factory, client);

        Assert.Contains("not both",
                        await session.CallError("create_note",
                                                new
                                                {
                                                    text    = "A",
                                                    entries = new[] { new { text = "B" } }
                                                }));

        Assert.Contains("500 characters", await session.CallError("create_note", new { title = new string('a', 501) }));
        Assert.Contains("Entry 2 has depth 2",
                        await session.CallError("create_note",
                                                new
                                                {
                                                    entries = new object[]
                                                    {
                                                        new { text = "A" },
                                                        new
                                                        {
                                                            text  = "B",
                                                            depth = 2
                                                        }
                                                    }
                                                }));

        Assert.Contains("8 levels",
                        await session.CallError("create_note",
                                                new
                                                {
                                                    entries = Enumerable.Range(0, 9)
                                                                        .Select(i => new
                                                                         {
                                                                             text  = "A",
                                                                             depth = i
                                                                         })
                                                                        .ToArray()
                                                }));

        Assert.Empty((await client.Pull(0)).Notes);
    }

    [Fact]
    public async Task Delete_LeavesATombstone()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var id = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(id, title: "Gone")]);
        var             cursor  = (await client.Pull(0)).Cursor;
        await using var session = await McpSession.Connect(factory, client);

        Assert.Equal("Gone", (await session.Change("delete_note", new { noteId = id })).Title);

        Assert.True((await client.Pull(cursor)).Notes.Single().Deleted);
        Assert.Contains("no note", await session.CallError("delete_note", new { noteId = id }));
    }

    [Fact]
    public async Task Entries_AreAddedMovedAndRemoved()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var list = Guid.CreateVersion7();
        var a    = Guid.CreateVersion7();
        var a1   = Guid.CreateVersion7();
        var b    = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Checklist(list, [Changes.Item(a, "A", children: Changes.Item(a1, "A1")), Changes.Item(b, "B")])]);
        await using var session = await McpSession.Connect(factory, client);

        // The end, beside an entry, and inside one
        await session.Change("add_entries",
                             new
                             {
                                 noteId = list,
                                 entries = new object[]
                                 {
                                     new { text = "C" },
                                     new
                                     {
                                         text  = "C1",
                                         depth = 1
                                     }
                                 }
                             });

        await session.Change("add_entries",
                             new
                             {
                                 noteId        = list,
                                 entries       = new[] { new { text = "0" } },
                                 beforeEntryId = a
                             });

        await session.Change("add_entries",
                             new
                             {
                                 noteId        = list,
                                 entries       = new[] { new { text = "A3" } },
                                 parentEntryId = a
                             });

        var added = await session.Change("add_entries",
                                         new
                                         {
                                             noteId       = list,
                                             entries      = new[] { new { text = "A2" } },
                                             afterEntryId = a1
                                         });

        var items = (await GetNote(client, list)).Items!;
        Assert.Equal(["0", "A", "B", "C"], GetTexts(items));
        Assert.Equal(["A1", "A2", "A3"], GetTexts(items[1].Children));
        Assert.Equal(["C1"], GetTexts(items[3].Children));
        Assert.Equal(items[1].Children[1].Id, Assert.Single(added.EntryIds!));

        // With its sub-entries
        await session.Change("move_entry",
                             new
                             {
                                 noteId        = list,
                                 entryId       = a,
                                 parentEntryId = b
                             });

        items = (await GetNote(client, list)).Items!;
        Assert.Equal(["0", "B", "C"], GetTexts(items));
        Assert.Equal(["A1", "A2", "A3"], GetTexts(items[1].Children[0].Children));

        Assert.Contains("its own sub-entries",
                        await session.CallError("move_entry",
                                                new
                                                {
                                                    noteId       = list,
                                                    entryId      = b,
                                                    afterEntryId = a1
                                                }));

        Assert.Contains("only one",
                        await session.CallError("move_entry",
                                                new
                                                {
                                                    noteId        = list,
                                                    entryId       = a,
                                                    beforeEntryId = b,
                                                    afterEntryId  = b
                                                }));

        Assert.Contains("no entry",
                        await session.CallError("update_entries",
                                                new
                                                {
                                                    noteId = list,
                                                    entries = new[]
                                                    {
                                                        new
                                                        {
                                                            entryId = Guid.NewGuid(),
                                                            text    = "X"
                                                        }
                                                    }
                                                }));

        await session.Change("update_entries",
                             new
                             {
                                 noteId = list,
                                 entries = new[]
                                 {
                                     new
                                     {
                                         entryId = b,
                                         text    = "B\r\nmore"
                                     },
                                     new
                                     {
                                         entryId = a1,
                                         text    = "First"
                                     }
                                 }
                             });

        // One inside another is fine
        await session.Change("remove_entries",
                             new
                             {
                                 noteId   = list,
                                 entryIds = new[] { a1, items[0].Id, items[1].Children[0].Children[1].Id }
                             });

        items = (await GetNote(client, list)).Items!;
        Assert.Equal(["B\nmore", "C"], GetTexts(items));
        Assert.Equal(["A3"], GetTexts(items[0].Children[0].Children));

        await session.Change("remove_entries",
                             new
                             {
                                 noteId   = list,
                                 entryIds = new[] { a, items[0].Children[0].Children[0].Id }
                             });

        Assert.Empty((await GetNote(client, list)).Items![0].Children);
    }

    [Fact]
    public async Task Get_ReadsLongNotesInPages()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var group = Guid.CreateVersion7();
        var text  = Guid.CreateVersion7();
        var list  = Guid.CreateVersion7();

        // The first page would end inside the emoji
        var content = $"{new string('a', 39_999)}😀{new string('b', 100)}";
        await client.Push([Changes.Group(group, "Work")],
                          [Changes.Note(text, text: content, groupId: group), Changes.Checklist(list, Enumerable.Range(0, 501).Select(i => Changes.Item(Guid.CreateVersion7(), $"E{i}")).ToArray())]);

        await using var session = await McpSession.Connect(factory, client);

        var note = await session.Call<NoteResponse>("get_note", new { noteId = text });
        Assert.Equal(("Work", true, NoteType.Text), (note.GroupName, note.CanChange, note.Type));
        Assert.Equal((content.Length, 39_999), (note.Content.Total, note.Content.NextOffset));
        var rest = await session.Call<NoteResponse>("get_note",
                                                    new
                                                    {
                                                        noteId = text,
                                                        offset = note.Content.NextOffset
                                                    });

        Assert.Equal(content, note.Content.Text + rest.Content.Text);
        Assert.Null(rest.Content.NextOffset);

        note = await session.Call<NoteResponse>("get_note", new { noteId = list });
        Assert.Equal((501, 500, 500), (note.Content.Total, note.Content.Entries!.Length, note.Content.NextOffset));
        rest = await session.Call<NoteResponse>("get_note",
                                                new
                                                {
                                                    noteId = list,
                                                    offset = 500
                                                });

        Assert.Equal("E500", Assert.Single(rest.Content.Entries!).Text);
    }

    [Fact]
    public async Task Organize_MovesPinsAndPlaces()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var group = Guid.CreateVersion7();
        var ids   = Enumerable.Range(0, 5).Select(_ => Guid.CreateVersion7()).ToArray();
        await client.Push([Changes.Group(group, "Work")],
        [
            Changes.Note(ids[0], title: "P1", sortKey: "a0", pinned: true),
            Changes.Note(ids[1], title: "P2", sortKey: "a1", pinned: true),
            Changes.Note(ids[2], title: "A", sortKey: "a0"),
            Changes.Note(ids[3], title: "B", sortKey: "a1", groupId: group),
            Changes.Note(ids[4], title: "C", sortKey: "a2")
        ]);

        await using var session = await McpSession.Connect(factory, client);

        await session.Change("organize_note",
                             new
                             {
                                 noteId       = ids[4],
                                 beforeNoteId = ids[3]
                             });

        Assert.Equal(["P1", "P2", "A", "C", "B"], await GetTitles(client));
        await session.Change("organize_note",
                             new
                             {
                                 noteId      = ids[2],
                                 afterNoteId = ids[3]
                             });

        Assert.Equal(["P1", "P2", "C", "B", "A"], await GetTitles(client));

        // Pinned notes are a list of their own
        Assert.Contains("Set pinned to true",
                        await session.CallError("organize_note",
                                                new
                                                {
                                                    noteId      = ids[2],
                                                    afterNoteId = ids[0]
                                                }));

        await session.Change("organize_note",
                             new
                             {
                                 noteId      = ids[2],
                                 afterNoteId = ids[0],
                                 pinned      = true
                             });

        Assert.Equal(["P1", "A", "P2", "C", "B"], await GetTitles(client));

        await session.Change("organize_note",
                             new
                             {
                                 noteId = ids[2],
                                 group  = group.ToString()
                             });

        Assert.Equal((group, true), ((await GetNote(client, ids[2])).GroupId, (await GetNote(client, ids[2])).Pinned));
        await session.Change("organize_note",
                             new
                             {
                                 noteId = ids[2],
                                 group  = "none",
                                 pinned = false
                             });

        Assert.Equal((null, false), ((await GetNote(client, ids[2])).GroupId, (await GetNote(client, ids[2])).Pinned));

        Assert.Contains("only one",
                        await session.CallError("organize_note",
                                                new
                                                {
                                                    noteId       = ids[2],
                                                    beforeNoteId = ids[3],
                                                    afterNoteId  = ids[4]
                                                }));

        Assert.Contains("next to itself",
                        await session.CallError("organize_note",
                                                new
                                                {
                                                    noteId       = ids[2],
                                                    beforeNoteId = ids[2]
                                                }));

        Assert.Contains("Give a group", await session.CallError("organize_note", new { noteId = ids[2] }));

        // The order makes no version, and the pin and the group are as before
        var history = await client.PullHistory();
        Assert.Equal((0, 0), (history.Versions[0].NoteCount, history.Versions[0].GroupCount));
        Assert.Equal((ids[2], VersionChangeKind.Unchanged), (history.Notes[^1].NoteId, history.Notes[^1].Kind));
        Assert.Equal(6, history.Notes.Length);
    }

    [Fact]
    public async Task OtherUsersNotes_DoNotExist()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("other", "password1");
        var group = Guid.CreateVersion7();
        var note  = Guid.CreateVersion7();
        await admin.Push([Changes.Group(group, "Admin's")], [Changes.Note(note, text: "Secret")]);
        var version = (await admin.PullHistory()).Notes.Single().Id;

        var other = factory.CreateApiClient();
        await other.Login("other", "password1");
        await using var session = await McpSession.Connect(factory, other);

        Assert.Empty((await session.Call<GroupListResponse>("list_groups")).Groups);
        Assert.Empty((await session.Call<NoteListResponse>("search_notes")).Notes);
        Assert.Empty((await session.Call<VersionListResponse>("list_versions")).Versions);
        Assert.Contains("no note", await session.CallError("get_note", new { noteId              = note }));
        Assert.Contains("no note", await session.CallError("delete_note", new { noteId           = note }));
        Assert.Contains("no version", await session.CallError("restore_version", new { versionId = version }));
        Assert.Contains("no group", await session.CallError("create_note", new { group           = group.ToString() }));
        Assert.Equal("Secret", (await GetNote(admin, note)).Text);
    }

    [Fact]
    public async Task Replace_ChangesOnlyThatPart()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var id = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(id, text: "one two one\nthree")]);
        await using var session = await McpSession.Connect(factory, client);

        await session.Change("replace_in_note",
                             new
                             {
                                 noteId  = id,
                                 oldText = "two one\r\nthree",
                                 newText = "two\nfour"
                             });

        Assert.Equal("one two\nfour", (await GetNote(client, id)).Text);

        Assert.Contains("doesn't contain",
                        await session.CallError("replace_in_note",
                                                new
                                                {
                                                    noteId  = id,
                                                    oldText = "One",
                                                    newText = ""
                                                }));

        Assert.Contains("more than once",
                        await session.CallError("replace_in_note",
                                                new
                                                {
                                                    noteId  = id,
                                                    oldText = "o",
                                                    newText = "0"
                                                }));

        Assert.Contains("old text is empty",
                        await session.CallError("replace_in_note",
                                                new
                                                {
                                                    noteId  = id,
                                                    oldText = "",
                                                    newText = "0"
                                                }));

        await session.Change("replace_in_note",
                             new
                             {
                                 noteId     = id,
                                 oldText    = "o",
                                 newText    = "0",
                                 replaceAll = true
                             });

        Assert.Equal("0ne tw0\nf0ur", (await GetNote(client, id)).Text);
    }

    [Fact]
    public async Task Search_ComesInPages()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.Push(notes: Enumerable.Range(1, 5).Select(i => Changes.Note(Guid.CreateVersion7(), title: $"N{i}", sortKey: $"a{i}")).ToArray());

        await using var session = await McpSession.Connect(factory, client);
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await session.Change("create_note", new { title = "New" });
        var last = (await client.Pull(0)).Notes.Single(n => n.Title == "N5");
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        await client.Push(notes: [Changes.Note(last.Id, last.Revision, "N5", "Changed", sortKey: "a5")]);

        var page = await session.Call<NoteListResponse>("search_notes", new { limit = 4 });
        Assert.Equal((6, 4), (page.Total, page.NextOffset));
        page = await session.Call<NoteListResponse>("search_notes",
                                                    new
                                                    {
                                                        limit  = 4,
                                                        offset = page.NextOffset
                                                    });

        Assert.Equal(["N4", "N5"], page.Notes.Select(n => n.Title));
        Assert.Null(page.NextOffset);

        var recent = await session.Call<NoteListResponse>("search_notes",
                                                          new
                                                          {
                                                              recentFirst = true,
                                                              limit       = 2
                                                          });

        Assert.Equal(["N5", "New"], recent.Notes.Select(n => n.Title));
    }

    [Fact]
    public async Task Search_FindsWordsWithoutCaseOrAccents()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var group = Guid.CreateVersion7();
        await client.Push([Changes.Group(group, "Lists")],
        [
            Changes.Note(Guid.CreateVersion7(), title: "Bevásárlás", text: "Kenyér és tej", sortKey: "a1", groupId: group),
            Changes.Note(Guid.CreateVersion7(), title: "Trip", text: $"{new string('x', 500)}\nBuy bread on the way", sortKey: "a2"),
            Changes.Checklist(Guid.CreateVersion7(),
                              [Changes.Item(Guid.CreateVersion7(), "Bread", true), Changes.Item(Guid.CreateVersion7(), "Milk", children: Changes.Item(Guid.CreateVersion7(), "Oat"))],
                              title: "Shop",
                              sortKey: "a3",
                              pinned: true)
        ]);

        await using var session = await McpSession.Connect(factory, client);

        // Everything, in the app's order
        var all = await session.Call<NoteListResponse>("search_notes");
        Assert.Equal(["Shop", "Bevásárlás", "Trip"], all.Notes.Select(n => n.Title));
        Assert.Equal(3, all.Total);
        Assert.Equal("[x] Bread\n[ ] Milk\n  [ ] Oat", all.Notes[0].Preview);
        Assert.Equal((3, 1), (all.Notes[0].Entries, all.Notes[0].CheckedEntries));
        Assert.Null(all.Notes[1].Entries);
        Assert.Equal(201, all.Notes[2].Preview.Length);

        var found = await session.Call<NoteListResponse>("search_notes", new { query = "TEJ bevasar" });
        Assert.Equal("Bevásárlás", Assert.Single(found.Notes).Title);

        // The preview starts at the match
        found = await session.Call<NoteListResponse>("search_notes", new { query = "bread" });
        Assert.Equal(["Shop", "Trip"], found.Notes.Select(n => n.Title));
        Assert.Equal("…Buy bread on the way", found.Notes[1].Preview);

        Assert.Equal("Bevásárlás", Assert.Single((await session.Call<NoteListResponse>("search_notes", new { group = group.ToString() })).Notes).Title);
        Assert.Equal(2, (await session.Call<NoteListResponse>("search_notes", new { group = "none" })).Total);
        Assert.Equal("Shop", Assert.Single((await session.Call<NoteListResponse>("search_notes", new { type = "Checklist" })).Notes).Title);
    }

    [Fact]
    public async Task ToolsForTheOtherType_NameTheRightOnes()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var text = Guid.CreateVersion7();
        var list = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(text), Changes.Checklist(list, [])]);
        await using var session = await McpSession.Connect(factory, client);

        Assert.Contains("add_entries",
                        await session.CallError("replace_in_note",
                                                new
                                                {
                                                    noteId  = list,
                                                    oldText = "a",
                                                    newText = "b"
                                                }));

        Assert.Contains("replace_in_note",
                        await session.CallError("add_entries",
                                                new
                                                {
                                                    noteId  = text,
                                                    entries = new[] { new { text = "A" } }
                                                }));
    }

    [Fact]
    public async Task Update_NeedsTheRevisionItRead()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var id = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(id, title: "Old", text: "Text")]);
        await using var session = await McpSession.Connect(factory, client);

        var read = await session.Call<NoteResponse>("get_note", new { noteId = id });
        var note = await session.Change("update_note",
                                        new
                                        {
                                            noteId   = id,
                                            revision = read.Revision,
                                            title    = "New"
                                        });

        Assert.Equal(("New", "Text"), ((await GetNote(client, id)).Title, (await GetNote(client, id)).Text));

        // Another device is faster
        await client.Push(notes: [Changes.Note(id, note.Revision, "New", "Phone")]);
        Assert.Contains("changed since you read it",
                        await session.CallError("update_note",
                                                new
                                                {
                                                    noteId   = id,
                                                    revision = note.Revision,
                                                    text     = "AI"
                                                }));

        Assert.Equal("Phone", (await GetNote(client, id)).Text);

        Assert.Contains("new title",
                        await session.CallError("update_note",
                                                new
                                                {
                                                    noteId   = id,
                                                    revision = note.Revision
                                                }));
    }
}