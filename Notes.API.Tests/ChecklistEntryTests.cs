using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     Checklist entries are stored as rows of NoteEntries, while the sync API still sends trees.
/// </summary>
public class ChecklistEntryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Guid Id()
        => Guid.CreateVersion7();

    private static ChecklistItemData Entry(Guid id, string text, bool isChecked = false, bool collapsed = false, ChecklistItemData[]? children = null)
        => new()
        {
            Id        = id,
            Text      = text,
            Checked   = isChecked,
            Collapsed = collapsed,
            Children  = [.. children ?? []]
        };

    private static int Count(IEnumerable<ChecklistItemData> tree)
        => tree.Sum(e => 1 + Count(e.Children));

    /// <summary>
    ///     Compares two trees by their JSON: ids, texts, flags, order and nesting.
    /// </summary>
    private static void AssertTree(List<ChecklistItemData> expected, List<ChecklistItemData>? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(JsonSerializer.Serialize(expected, TestExtensions.Json), JsonSerializer.Serialize(actual, TestExtensions.Json));
    }

    [Fact]
    public async Task DeleteAndPurge_LeaveNoEntryRows()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Checklist(noteId, [Entry(Id(), "Parent", children: [Entry(Id(), "Child", children: [Entry(Id(), "Grandchild")])])])]);

        var deleted = await client.Push(notes: [Changes.Note(noteId, 1, deleted: true)]);

        Assert.Equal(SyncResultStatus.Applied, deleted.Notes[0].Status);
        Assert.Null(deleted.Notes[0].Note?.Items);
        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(0, await db.NoteEntries.CountAsync(Ct));

            // A note that a version still has isn't purged
            await db.Versions.ExecuteDeleteAsync(Ct);
        }

        // Past the 90 days of Maintenance:KeepDeletedForDays
        factory.Clock.Advance(TimeSpan.FromDays(91));
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(0, await db.Notes.CountAsync(Ct));
            Assert.Equal(0, await db.NoteEntries.CountAsync(Ct));
        }
    }

    [Fact]
    public async Task DeleteUser_RemovesTheirEntries()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             bob     = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        var bobData = await AdminTests.CreateUser(admin, "bob", "bob-password");
        await bob.Login("bob", "bob-password");
        var adminNote = Guid.CreateVersion7();
        await admin.Push(notes: [Changes.Checklist(adminNote, [Entry(Id(), "Admin's")])]);
        await bob.Push(notes: [Changes.Checklist(Guid.CreateVersion7(), [Entry(Id(), "Parent", children: [Entry(Id(), "Child", children: [Entry(Id(), "Grandchild")])]), Entry(Id(), "Second")])]);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.Delete($"/api/Admin/Users/{bobData.Id}")).StatusCode);

        await using var db = factory.CreateDbContext();
        Assert.Equal([adminNote], await db.NoteEntries.Select(x => x.NoteId).ToListAsync(Ct));
    }

    [Fact]
    public async Task Migration_CopiesTheJsonTreesIntoRows()
    {
        var directory = NotesApiFactory.NewDirectory();
        Directory.CreateDirectory(directory);
        var options = new DbContextOptionsBuilder<NotesDbContext>().UseSqlite($"Data Source={Path.Combine(directory, "notes.db")}",
                                                                              o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                                                                   .Options;

        var checklistId = Guid.CreateVersion7();
        var emptyId     = Guid.CreateVersion7();
        var textId      = Guid.CreateVersion7();
        List<ChecklistItemData> tree =
        [
            Entry(Id(),
                  "Útlevél \"quoted\" \\ back",
                  true,
                  children: [Entry(Id(), "Child", collapsed: true, children: [Entry(Id(), "Grandchild", true)]), Entry(Id(), "Second child")]),
            Entry(Id(), ""),
            Entry(Id(), "Two\nlines")
        ];

        try
        {
            await using (var db = new NotesDbContext(options))
            {
                await db.Database.MigrateAsync("Initial", Ct);

                // Written the way the old ChecklistItemsConverter wrote them
                var json = JsonSerializer.Serialize(tree, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                var now  = "2026-12-10T00:00:00.0000000Z";
                await db.Database.ExecuteSqlAsync($"INSERT INTO Users (UserName, NormalizedUserName, PasswordHash, IsAdmin, CreatedAt) VALUES ('bob', 'BOB', 'x', 0, {now})", Ct);
                foreach (var (id, type, text, items) in new[] { (checklistId, NoteType.Checklist, null, json), (emptyId, NoteType.Checklist, null, "[]"), (textId, NoteType.Text, "Text", (string?) null) })
                    await db.Database.ExecuteSqlAsync($"""
                                                       INSERT INTO Notes (Id, UserId, Type, Title, Text, Items, SortKey, Revision, CreatedAt, UpdatedAt)
                                                       VALUES ({id.ToString().ToUpperInvariant()}, 1, {(int) type}, 'Note', {text}, {items}, 'a', 1, {now}, {now})
                                                       """,
                                                      Ct);
            }

            await using (var db = new NotesDbContext(options))
            {
                await db.Database.MigrateAsync(Ct);

                var notes = await db.Notes.Include(n => n.Entries).ToDictionaryAsync(n => n.Id, Ct);
                AssertTree(tree, SyncMaps.ToItemData(notes[checklistId]));
                AssertTree([], SyncMaps.ToItemData(notes[emptyId]));
                Assert.Null(SyncMaps.ToItemData(notes[textId]));
                Assert.Equal("Text", notes[textId].Text);
                Assert.Equal(Count(tree), await db.NoteEntries.CountAsync(Ct));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Push_ReshapedTrees_RoundTrip()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        var (a, b, c, d, e, f, g) = (Id(), Id(), Id(), Id(), Id(), Id(), Id());

        List<ChecklistItemData>[] trees =
        [
            [Entry(a, "A", children: [Entry(b, "B"), Entry(c, "C", children: [Entry(d, "D")])]), Entry(e, "E")],

            // Reordered, with a new text and flags
            [Entry(e, "E"), Entry(a, "A2", true, true, [Entry(c, "C", children: [Entry(d, "D")]), Entry(b, "B")])],

            // Nested three levels deep
            [Entry(a, "A2", true, true, [Entry(c, "C", children: [Entry(d, "D", children: [Entry(e, "E")])]), Entry(b, "B")])],

            // Moved back to the root with its child
            [Entry(a, "A2", true, true, [Entry(c, "C"), Entry(b, "B")]), Entry(d, "D", children: [Entry(e, "E")])],

            // Parent and child swapped
            [Entry(a, "A2", true, true, [Entry(c, "C"), Entry(b, "B")]), Entry(e, "E", children: [Entry(d, "D")])],

            // A removed while its children move out of it, and a new entry
            [Entry(c, "C"), Entry(b, "B"), Entry(e, "E", children: [Entry(d, "D")]), Entry(f, "F")],

            // A new parent takes existing entries
            [Entry(g, "G", children: [Entry(c, "C"), Entry(b, "B")]), Entry(e, "E", children: [Entry(d, "D")]), Entry(f, "F")],

            // A subtree removed
            [Entry(g, "G", children: [Entry(c, "C"), Entry(b, "B")]), Entry(f, "F")],

            // Emptied
            []
        ];

        long? revision = null;
        foreach (var tree in trees)
        {
            var result = await client.Push(notes: [Changes.Checklist(noteId, [.. tree], revision)]);

            Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
            AssertTree(tree, result.Notes[0].Note?.Items);
            AssertTree(tree, Assert.Single((await client.Pull(0)).Notes).Items);
            await using var db = factory.CreateDbContext();
            Assert.Equal(Count(tree), await db.NoteEntries.CountAsync(x => x.NoteId == noteId, Ct));
            revision = result.Notes[0].Note?.Revision;
        }
    }

    [Fact]
    public async Task Push_SameEntryIdsInTwoNotes_AreKeptApart()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var original = Guid.CreateVersion7();
        var copy     = Guid.CreateVersion7();
        var (a, b) = (Id(), Id());
        List<ChecklistItemData> originalTree = [Entry(a, "Original", children: [Entry(b, "Child")])];
        List<ChecklistItemData> editedCopy   = [Entry(b, "Child", true), Entry(a, "Copy edited")];

        // A conflict copy keeps the entry ids
        await client.Push(notes: [Changes.Checklist(original, [.. originalTree]), Changes.Checklist(copy, [Entry(a, "Copy", children: [Entry(b, "Child")])], sortKey: "b")]);
        var result = await client.Push(notes: [Changes.Checklist(copy, [.. editedCopy], 1, sortKey: "b")]);

        Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
        var notes = (await client.Pull(0)).Notes.ToDictionary(n => n.Id);
        AssertTree(originalTree, notes[original].Items);
        AssertTree(editedCopy, notes[copy].Items);
        await using var db = factory.CreateDbContext();
        Assert.Equal(4, await db.NoteEntries.CountAsync(Ct));
    }

    [Fact]
    public async Task Push_UnchangedChecklist_KeepsItsRevision()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        var (a, b, c) = (Id(), Id(), Id());
        await client.Push(notes: [Changes.Checklist(noteId, [Entry(a, "A", children: [Entry(b, "B")]), Entry(c, "C")])]);

        List<ChecklistItemData>[] pushes =
        [
            // The same tree
            [Entry(a, "A", children: [Entry(b, "B")]), Entry(c, "C")],

            // Only a flag
            [Entry(a, "A", children: [Entry(b, "B", true)]), Entry(c, "C")],

            // Only the order
            [Entry(c, "C"), Entry(a, "A", children: [Entry(b, "B", true)])],

            // Only the nesting
            [Entry(c, "C"), Entry(a, "A"), Entry(b, "B", true)]
        ];

        long[] expected = [1, 2, 3, 4];
        for (var i = 0; i < pushes.Length; i++)
        {
            var result = await client.Push(notes:
            [
                Changes.Checklist(noteId,
                                  [.. pushes[i]],
                                  i == 0
                                      ? 1
                                      : expected[i - 1])
            ]);

            Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
            Assert.Equal(expected[i], result.Notes[0].Note?.Revision);
        }

        Assert.Equal(4, (await client.Pull(0)).Cursor);
    }
}