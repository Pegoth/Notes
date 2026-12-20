using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Enums;
using Notes.API.Models.Responses.Mcp.Sub;
using Notes.API.Tests.Infrastructure;
using Notes.Persistence.Models.Enums;
using static Notes.API.Tests.Infrastructure.ConnectorExtensions;

namespace Notes.API.Tests;

/// <summary>
///     What a connection sees and changes when some groups are off limits or read only, in the notes, the groups and the history.
/// </summary>
public class McpAccessTests
{
    private const string NoNote    = "There is no note with this id.";
    private const string NoGroup   = "There is no group with this id.";
    private const string NoVersion = "There is no version with this id.";

    private readonly Guid _hidden   = Guid.CreateVersion7();
    private readonly Guid _open     = Guid.CreateVersion7();
    private readonly Guid _readOnly = Guid.CreateVersion7();

    /// <summary>
    ///     Three groups, with a connection that may do everything in one, only read the second, and not see the third.
    /// </summary>
    private async Task<(HttpClient Client, McpSession Session)> Setup(NotesApiFactory factory, GroupAccess ungrouped = GroupAccess.Full, GroupAccess otherGroups = GroupAccess.Full)
    {
        var client = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(_open, "Open", sortKey: "a1"), Changes.Group(_hidden, "Hidden", sortKey: "a2"), Changes.Group(_readOnly, "Read only", sortKey: "a3")]);

        var permissions = Permissions(null,
                                      otherGroups,
                                      ungrouped,
                                      (_open, GroupAccess.Full),
                                      (_hidden, GroupAccess.None),
                                      (_readOnly, GroupAccess.Read));

        return (client, await McpSession.Connect(factory, client, permissions));
    }

    private static async Task<Guid> AddNote(HttpClient client, Guid? groupId, string title = "Title", string text = "Text", string sortKey = "a0")
    {
        var id = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(id, title: title, text: text, groupId: groupId, sortKey: sortKey)]);
        return id;
    }

    /// <summary>
    ///     Changes a note as the user's own app would.
    /// </summary>
    private static async Task EditNote(HttpClient client, Guid id, string text, Guid? groupId)
    {
        var note = (await client.Pull(0)).Notes.Single(n => n.Id == id);
        await client.Push(notes:
        [
            Changes.Note(id,
                         note.Revision,
                         note.Title,
                         text,
                         groupId,
                         note.SortKey)
        ]);
    }

    private static async Task DeleteNote(HttpClient client, Guid id)
        => await client.Push(notes: [Changes.Note(id, (await client.Pull(0)).Notes.Single(n => n.Id == id).Revision, deleted: true)]);

    private static async Task DeleteGroup(HttpClient client, Guid id)
        => await client.Push([Changes.Group(id, "", (await client.Pull(0)).Groups.Single(g => g.Id == id).Revision, true)]);

    private static async Task<string[]> GetVersionTitles(McpSession session, object? arguments = null)
        => (await session.Call<VersionListResponse>("list_versions", arguments)).Versions.Select(v => v.Title).ToArray();

    [Theory]
    [InlineData(GroupAccess.Full)]
    [InlineData(GroupAccess.Read)]
    public async Task Restore_WithoutItsGroupNeedsAccessOutside(GroupAccess ungrouped)
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory, ungrouped);
        await using var _ = session;

        var id = await AddNote(client, _open, "Back");
        await DeleteNote(client, id);
        await DeleteGroup(client, _open);

        var version = Assert.Single((await session.Call<VersionListResponse>("list_versions", new { kind = "Deleted" })).Versions).VersionId;
        if (ungrouped is GroupAccess.Full)
        {
            await session.Change("restore_version", new { versionId = version });
            Assert.Null((await client.Pull(0)).Notes.Single().GroupId);
        }
        else
        {
            Assert.Contains("group is gone", await session.CallError("restore_version", new { versionId = version }));
            Assert.Empty((await client.Pull(0)).Notes);
        }
    }

    [Fact]
    public async Task ConnectionAccess_ShowsTheGroupItMade()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory, otherGroups: GroupAccess.Read);
        await using var _ = session;

        var created = await session.Call<GroupSummaryData>("create_group", new { name = "Mine" });

        var permissions = Assert.Single((await client.GetConnections()).Connections).Permissions;
        Assert.Equal(GroupAccess.Full, permissions.Groups.Single(g => g.GroupId == created.Id).Access);
    }

    [Fact]
    public async Task Groups_AreCreatedChangedAndDeleted()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory, otherGroups: GroupAccess.None);
        await using var _ = session;

        // New groups are off limits, but not the one it made itself
        var created = await session.Call<GroupSummaryData>("create_group", new { name = " Mine " });
        await client.Push([Changes.Group(Guid.CreateVersion7(), "Other", sortKey: "a5")]);
        Assert.Equal(["Open", "Read only", "Mine"], (await session.Call<GroupListResponse>("list_groups")).Groups.Select(g => g.Name));
        var note = await session.Change("create_note",
                                        new
                                        {
                                            title = "In mine",
                                            group = created.Id.ToString()
                                        });

        var updated = await session.Call<GroupSummaryData>("update_group",
                                                           new
                                                           {
                                                               groupId        = created.Id,
                                                               name           = "Renamed",
                                                               hiddenFromHome = true,
                                                               beforeGroupId  = _open
                                                           });

        Assert.Equal(("Renamed", true, 1), (updated.Name, updated.HiddenFromHome, updated.Notes));
        var groups = (await client.Pull(0)).Groups.OrderBy(g => g.SortKey, StringComparer.Ordinal).ToList();
        Assert.Equal(["Renamed", "Open", "Hidden", "Read only", "Other"], groups.Select(g => g.Name));
        Assert.True(groups[0].HiddenFromHome);

        // Right after Open, before the group it doesn't see
        await session.Call<GroupSummaryData>("update_group",
                                             new
                                             {
                                                 groupId      = created.Id,
                                                 afterGroupId = _open
                                             });

        Assert.Equal(["Open", "Renamed", "Hidden", "Read only", "Other"],
                     (await client.Pull(0)).Groups.OrderBy(g => g.SortKey, StringComparer.Ordinal).Select(g => g.Name));

        Assert.Contains("1 to 100",
                        await session.CallError("update_group",
                                                new
                                                {
                                                    groupId = created.Id,
                                                    name    = ""
                                                }));

        Assert.Contains("1 to 100", await session.CallError("create_group", new { name = " " }));
        Assert.Contains("next to itself",
                        await session.CallError("update_group",
                                                new
                                                {
                                                    groupId      = created.Id,
                                                    afterGroupId = created.Id
                                                }));

        Assert.Contains("Give a name", await session.CallError("update_group", new { groupId = created.Id }));

        // The notes stay
        Assert.Equal(("Renamed", 1),
                     await session.Call<GroupSummaryData>("delete_group", new { groupId = created.Id }) is var deleted
                         ? (deleted.Name, deleted.Notes)
                         : default);

        Assert.Null((await session.Call<NoteResponse>("get_note", new { noteId = note.NoteId })).GroupId);
    }

    [Fact]
    public async Task HiddenGroups_DoNotExist()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory, GroupAccess.None);
        await using var _ = session;

        var hidden    = await AddNote(client, _hidden, "Secret");
        var ungrouped = await AddNote(client, null, "Loose");
        var open      = await AddNote(client, _open, "Visible");
        var version   = (await client.PullHistory()).Notes.Single(c => c.NoteId == hidden).Id;

        var groups = await session.Call<GroupListResponse>("list_groups");
        Assert.Equal([("Open", 1, true), ("Read only", 0, false)], groups.Groups.Select(g => (g.Name, g.Notes, g.CanChange)));
        Assert.Null(groups.Ungrouped);

        var notes = await session.Call<NoteListResponse>("search_notes");
        Assert.Equal(("Visible", 1), (Assert.Single(notes.Notes).Title, notes.Total));
        Assert.Empty((await session.Call<NoteListResponse>("search_notes", new { query = "secret" })).Notes);
        Assert.Empty((await session.Call<NoteListResponse>("search_notes", new { group = "none" })).Notes);
        Assert.Equal(NoGroup, await session.CallError("search_notes", new { group  = _hidden.ToString() }));
        Assert.Equal(NoGroup, await session.CallError("list_versions", new { group = _hidden.ToString() }));

        // The same answer as for an id that was never used
        foreach (var id in new[] { hidden, ungrouped, Guid.NewGuid() })
        {
            Assert.Equal(NoNote, await session.CallError("get_note", new { noteId = id }));
            Assert.Equal(NoNote,
                         await session.CallError("replace_in_note",
                                                 new
                                                 {
                                                     noteId  = id,
                                                     oldText = "Text",
                                                     newText = ""
                                                 }));

            Assert.Equal(NoNote,
                         await session.CallError("update_note",
                                                 new
                                                 {
                                                     noteId   = id,
                                                     revision = 1,
                                                     title    = "X"
                                                 }));

            Assert.Equal(NoNote,
                         await session.CallError("organize_note",
                                                 new
                                                 {
                                                     noteId = id,
                                                     pinned = true
                                                 }));

            Assert.Equal(NoNote,
                         await session.CallError("organize_note",
                                                 new
                                                 {
                                                     noteId       = open,
                                                     beforeNoteId = id
                                                 }));

            Assert.Equal(NoNote, await session.CallError("delete_note", new { noteId   = id }));
            Assert.Equal(NoNote, await session.CallError("list_versions", new { noteId = id }));
        }

        Assert.Equal(NoVersion, await session.CallError("get_version", new { versionId     = version }));
        Assert.Equal(NoVersion, await session.CallError("restore_version", new { versionId = version }));
        Assert.Equal(NoVersion, await session.CallError("get_version", new { versionId     = 1_000_000 }));
        Assert.Equal(NoGroup,
                     await session.CallError("update_group",
                                             new
                                             {
                                                 groupId = _hidden,
                                                 name    = "X"
                                             }));

        Assert.Equal(NoGroup,
                     await session.CallError("update_group",
                                             new
                                             {
                                                 groupId       = _open,
                                                 beforeGroupId = _hidden
                                             }));

        Assert.Equal(NoGroup, await session.CallError("delete_group", new { groupId = _hidden }));
        Assert.Equal(NoGroup, await session.CallError("create_note", new { group    = _hidden.ToString() }));
        Assert.Equal(NoGroup,
                     await session.CallError("organize_note",
                                             new
                                             {
                                                 noteId = open,
                                                 group  = _hidden.ToString()
                                             }));

        // Nor may a note leave or be created outside the groups
        Assert.Contains("outside the groups",
                        await session.CallError("organize_note",
                                                new
                                                {
                                                    noteId = open,
                                                    group  = "none"
                                                }));

        Assert.Contains("outside the groups", await session.CallError("create_note", new { title = "X" }));
        Assert.Equal(3, (await client.Pull(0)).Notes.Length);
    }

    [Fact]
    public async Task History_FollowsDeletedNotesAndGroups()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        // Deleted in the hidden group, and deleted after its group was
        var deleted = await AddNote(client, _hidden, "Deleted");
        await DeleteNote(client, deleted);
        var loose = await AddNote(client, _hidden, "Loose");
        var open  = await AddNote(client, _open, "Open");
        await DeleteNote(client, open);

        Assert.Equal(["Open", "Open"], await GetVersionTitles(session));
        Assert.Equal(["Open"], await GetVersionTitles(session, new { kind          = "Deleted" }));
        Assert.Equal(["Open", "Open"], await GetVersionTitles(session, new { group = _open.ToString() }));
        Assert.Empty(await GetVersionTitles(session, new { group                   = "none" }));

        // The note is without a group now and can be read, but not what it was in the hidden group, nor that it left it
        await DeleteGroup(client, _hidden);
        Assert.Equal("Loose", (await session.Call<NoteResponse>("get_note", new { noteId = loose })).Title);
        Assert.Equal(["Open", "Open"], await GetVersionTitles(session));
        Assert.Empty(await GetVersionTitles(session, new { noteId                  = loose }));
        Assert.Equal(NoNote, await session.CallError("list_versions", new { noteId = deleted }));
    }

    [Fact]
    public async Task History_HidesTheVersionsOfHiddenGroups()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        // Each edit becomes a version of its own
        var id = await AddNote(client, _open, text: "Open 1");
        factory.Clock.Advance(TimeSpan.FromMinutes(20));
        await EditNote(client, id, "Secret", _hidden);

        // Now the whole note is out of sight
        Assert.Equal(NoNote, await session.CallError("list_versions", new { noteId = id }));
        Assert.Empty((await session.Call<VersionListResponse>("list_versions")).Versions);

        factory.Clock.Advance(TimeSpan.FromMinutes(20));
        await EditNote(client, id, "Open 2", _open);

        factory.Clock.Advance(TimeSpan.FromMinutes(20));
        await EditNote(client, id, "Open 3", _open);

        // Moving there and back holds the hidden text too, after the one and before the other
        var versions = (await session.Call<VersionListResponse>("list_versions", new { noteId = id })).Versions;
        Assert.Equal([VersionKind.Edited, VersionKind.Created], versions.Select(v => v.Kind));
        Assert.Equal("Open 3", (await session.Call<VersionResponse>("get_version", new { versionId = versions[0].VersionId })).Content.Text);
        Assert.Equal("Open 1", (await session.Call<VersionResponse>("get_version", new { versionId = versions[1].VersionId })).Content.Text);

        var moves = (await client.PullHistory()).Notes.Where(c => c.Before?.Text == "Secret" || c.After?.Text == "Secret").ToList();
        Assert.Equal(2, moves.Count);
        foreach (var move in moves)
        {
            Assert.Equal(NoVersion, await session.CallError("get_version", new { versionId     = move.Id }));
            Assert.Equal(NoVersion, await session.CallError("restore_version", new { versionId = move.Id }));
        }
    }

    [Fact]
    public async Task Order_CountsTheHiddenNotes()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        var first = await AddNote(client, _open, "First", sortKey: "a1");
        await AddNote(client, _hidden, "Hidden", sortKey: "a2");
        await AddNote(client, _open, "Second", sortKey: "a3");
        var moved = await AddNote(client, _open, "Moved", sortKey: "a4");

        // Right after the first note, so it doesn't tie with the hidden one
        await session.Change("organize_note",
                             new
                             {
                                 noteId      = moved,
                                 afterNoteId = first
                             });

        var notes = (await client.Pull(0)).Notes.OrderBy(n => n.SortKey, StringComparer.Ordinal).ToList();
        Assert.Equal(["First", "Moved", "Hidden", "Second"], notes.Select(n => n.Title));
        Assert.Equal(4, notes.Select(n => n.SortKey).Distinct().Count());
    }

    [Fact]
    public async Task ReadOnlyGroups_CannotChange()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        var id   = await AddNote(client, _readOnly, "Read");
        var open = await AddNote(client, _open);
        var list = Guid.CreateVersion7();
        var item = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Checklist(list, [Changes.Item(item, "A")])]);
        var listRevision = (await client.Pull(0)).Notes.Single(n => n.Id == list).Revision;
        await client.Push(notes:
        [
            new
            {
                id           = list,
                baseRevision = listRevision,
                deleted      = false,
                groupId      = _readOnly,
                type         = NoteType.Checklist,
                title        = "List",
                items        = new[] { Changes.Item(item, "A") },
                sortKey      = "a",
                pinned       = false
            }
        ]);

        var cursor = (await client.Pull(0)).Cursor;

        var note = await session.Call<NoteResponse>("get_note", new { noteId = id });
        Assert.Equal(("Read", false), (note.Title, note.CanChange));

        (string Tool, object Arguments)[] calls =
        [
            ("replace_in_note", new
                {
                    noteId  = id,
                    oldText = "Text",
                    newText = ""
                }),
            ("update_note", new
                {
                    noteId   = id,
                    revision = note.Revision,
                    title    = "X"
                }),
            ("organize_note", new
                {
                    noteId = id,
                    pinned = true
                }),
            ("organize_note", new
                {
                    noteId = id,
                    group  = _open.ToString()
                }),
            ("organize_note", new
                {
                    noteId = open,
                    group  = _readOnly.ToString()
                }),
            ("delete_note", new { noteId = id }),
            ("add_entries", new
                {
                    noteId  = list,
                    entries = new[] { new { text = "B" } }
                }),
            ("update_entries", new
                {
                    noteId = list,
                    entries = new[]
                    {
                        new
                        {
                            entryId = item,
                            text    = "B"
                        }
                    }
                }),
            ("check_entries", new
                {
                    noteId   = list,
                    entryIds = new[] { item }
                }),
            ("move_entry", new
                {
                    noteId  = list,
                    entryId = item
                }),
            ("remove_entries", new
                {
                    noteId   = list,
                    entryIds = new[] { item }
                }),
            ("create_note", new { group = _readOnly.ToString() }),
            ("update_group", new
                {
                    groupId = _readOnly,
                    name    = "X"
                }),
            ("delete_group", new { groupId      = _readOnly }),
            ("restore_version", new { versionId = (await client.PullHistory()).Notes.Single(c => c.NoteId == id).Id })
        ];

        foreach (var (tool, arguments) in calls)
            Assert.Contains("may only read", await session.CallError(tool, arguments));

        // Nothing changed
        Assert.Equal(cursor, (await client.Pull(0)).Cursor);

        // Placing another note next to one of it doesn't change it
        await session.Change("organize_note",
                             new
                             {
                                 noteId      = open,
                                 afterNoteId = id
                             });
    }

    [Fact]
    public async Task Restore_BringsADeletedNoteBack()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        var id = await AddNote(client, _open, "Back", sortKey: "a5");
        await DeleteNote(client, id);

        var version = Assert.Single((await session.Call<VersionListResponse>("list_versions", new { kind = "Deleted" })).Versions);
        Assert.True(version.NoteDeleted);
        await session.Change("restore_version", new { versionId = version.VersionId });

        var note = (await client.Pull(0)).Notes.Single();
        Assert.Equal((id, "Back", "Text", _open, "a5"), (note.Id, note.Title, note.Text, note.GroupId, note.SortKey));
        Assert.Equal(VersionChangeKind.Restored, (await client.PullHistory()).Notes[^1].Kind);
    }

    [Fact]
    public async Task Restore_IsANewEdit()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        var item = Guid.CreateVersion7();
        var id   = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(item, "A", true)], title: "Before", sortKey: "a1")]);
        var created = (await client.PullHistory()).Notes.Single().Id;
        factory.Clock.Advance(TimeSpan.FromMinutes(20));

        // Turned into a text, moved and pinned meanwhile
        var revision = (await client.Pull(0)).Notes.Single().Revision;
        await client.Push(notes:
        [
            Changes.Note(id,
                         revision,
                         "After",
                         "Text",
                         _open,
                         "a7",
                         pinned: true)
        ]);

        var version = await session.Call<VersionResponse>("get_version", new { versionId = created });
        Assert.Equal((item, "A", true),
                     Assert.Single(version.Content.Entries!) is var entry
                         ? (entry.Id, entry.Text, entry.Checked)
                         : default);

        await session.Change("restore_version", new { versionId = created });

        var note = (await client.Pull(0)).Notes.Single();
        Assert.Equal(("Before", NoteType.Checklist, null), (note.Title, note.Type, note.Text));
        Assert.Equal((item, true), (note.Items!.Single().Id, note.Items!.Single().Checked));
        Assert.Equal((_open, "a7", true), (note.GroupId, note.SortKey, note.Pinned));

        var history = await client.PullHistory();
        Assert.Equal((VersionChangeKind.Edited, "Script"), (history.Notes[^1].Kind, history.Versions[0].DeviceName));
    }

    [Fact]
    public async Task Versions_ComeInPagesWithTheirDevice()
    {
        await using var factory = new NotesApiFactory();
        var (client, session) = await Setup(factory);
        await using var _ = session;

        for (var i = 1; i <= 5; i++)
            await AddNote(client, _open, $"N{i}");

        var own = await session.Change("create_note", new { title = "Own" });

        var page = await session.Call<VersionListResponse>("list_versions", new { limit = 4 });
        Assert.Equal(["Own", "N5", "N4", "N3"], page.Versions.Select(v => v.Title));
        Assert.Equal((own.NoteId, "Script", true), (page.Versions[0].NoteId, page.Versions[0].Device, page.Versions[0].ByThisConnection));
        Assert.Equal(("Web browser", false), (page.Versions[1].Device, page.Versions[1].ByThisConnection));

        page = await session.Call<VersionListResponse>("list_versions",
                                                       new
                                                       {
                                                           limit           = 4,
                                                           beforeVersionId = page.NextBeforeVersionId
                                                       });

        Assert.Equal(["N2", "N1"], page.Versions.Select(v => v.Title));
        Assert.Null(page.NextBeforeVersionId);
    }
}