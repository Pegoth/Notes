using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class SyncTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("""{"groups": [], "notes": [null]}""")]
    [InlineData("""{"groups": null, "notes": []}""")]
    [InlineData("""{"groups": []}""")]
    [InlineData("""{"groups": [""")]
    public async Task Push_MalformedBody_Returns400(string json)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PushJson(json);

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task GroupKeyBackfill_KeysOldGroupsAlphabeticallyPerUser()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var names = new[] { "beta", "Élelmiszer", "Alpha", "Utazás", "zebra", "Ügyek" };
        var ids   = names.ToDictionary(n => n, _ => Guid.CreateVersion7());
        await client.Push([.. names.Select(n => Changes.Group(ids[n], n, sortKey: "x"))]);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotesDbContext>();
            await db.Groups.ExecuteUpdateAsync(s => s.SetProperty(g => g.SortKey, ""), Ct);
            Assert.Equal(names.Length, await GroupKeyBackfill.RunAsync(db, Ct));
            Assert.Equal(0, await GroupKeyBackfill.RunAsync(db, Ct));
        }

        var groups = (await client.Pull(0)).Groups.OrderBy(g => g.SortKey, StringComparer.Ordinal).ToList();
        Assert.Equal(["Alpha", "beta", "Élelmiszer", "Ügyek", "Utazás", "zebra"], groups.Select(g => g.Name));
        Assert.Equal(["a0", "a1", "a2", "a3", "a4", "a5"], groups.Select(g => g.SortKey));

        // Past the one-digit keys
        Assert.Equal(["az", "b00", "b01", "bzz", "c000"], new[] { 61, 62, 63, 62 + 3843, 62 + 3844 }.Select(GroupKeyBackfill.GetKey));
    }

    [Fact]
    public async Task Pull_CursorAheadOfTheServer_IsFull()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId)]);

        // A client that synced with a database that was later restored from a backup
        var pull = await client.Pull(1000);

        Assert.True(pull.Full);
        Assert.Equal(1, pull.Cursor);
        Assert.Equal([noteId], pull.Notes.Select(n => n.Id));
    }

    [Fact]
    public async Task Pull_NegativeCursor_Returns400()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        await (await client.Get("/api/Sync?since=-1")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Push_AnotherUsersIds_AreRejectedWithoutRevealingTheRows()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             bob     = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("bob", "bob-password");
        await bob.Login("bob", "bob-password");
        var groupId = Guid.CreateVersion7();
        var noteId  = Guid.CreateVersion7();
        await admin.Push([Changes.Group(groupId, "Admin's")], [Changes.Note(noteId, title: "Admin's")]);

        var edit   = await bob.Push([Changes.Group(groupId, "Bob's", 1)], [Changes.Note(noteId, 1, "Bob's")]);
        var delete = await bob.Push([Changes.Group(groupId, "", 1, true)], [Changes.Note(noteId, 1, deleted: true)]);

        foreach (var response in new[] { edit, delete })
        {
            Assert.Equal(SyncResultStatus.Rejected, response.Groups[0].Status);
            Assert.Equal(ErrorCodes.IdConflict, response.Groups[0].Error);
            Assert.Null(response.Groups[0].Group);
            Assert.Equal(SyncResultStatus.Rejected, response.Notes[0].Status);
            Assert.Equal(ErrorCodes.IdConflict, response.Notes[0].Error);
            Assert.Null(response.Notes[0].Note);
        }

        var bobs = await bob.Pull(0);
        Assert.Equal(0, bobs.Cursor);
        Assert.Empty(bobs.Groups);
        Assert.Empty(bobs.Notes);

        var admins = await admin.Pull(0);
        Assert.Equal("Admin's", Assert.Single(admins.Groups).Name);
        Assert.Equal("Admin's", Assert.Single(admins.Notes).Title);
    }

    [Fact]
    public async Task Push_Checklist_RoundTripsTheTree()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        var parent = Guid.CreateVersion7();
        var child  = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId)]);

        // Converted from a text note
        var result = await client.Push(notes:
        [
            Changes.Checklist(noteId,
                              [Changes.Item(parent, "Parent", collapsed: true, children: Changes.Item(child, "Child", true)), Changes.Item(Guid.CreateVersion7(), "")],
                              1)
        ]);

        Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
        var note = Assert.Single((await client.Pull(0)).Notes);
        Assert.Equal(NoteType.Checklist, note.Type);
        Assert.Null(note.Text);
        Assert.NotNull(note.Items);
        Assert.Equal(2, note.Items.Count);
        Assert.Equal(parent, note.Items[0].Id);
        Assert.True(note.Items[0].Collapsed);
        Assert.False(note.Items[0].Checked);
        var pulledChild = Assert.Single(note.Items[0].Children);
        Assert.Equal(child, pulledChild.Id);
        Assert.Equal("Child", pulledChild.Text);
        Assert.True(pulledChild.Checked);
        Assert.Empty(pulledChild.Children);
    }

    [Fact]
    public async Task Push_CreatesAndUpdates_AndPullReturnsOnlyNewerChanges()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var groupId = Guid.CreateVersion7();
        var noteId  = Guid.CreateVersion7();

        var created = await client.Push([Changes.Group(groupId, "Work")], [Changes.Note(noteId, groupId: groupId)]);

        var group = Assert.Single(created.Groups);
        Assert.Equal(SyncResultStatus.Applied, group.Status);
        Assert.Equal(1, group.Group?.Revision);
        Assert.Equal("Work", group.Group?.Name);
        var note = Assert.Single(created.Notes);
        Assert.Equal(SyncResultStatus.Applied, note.Status);
        Assert.Equal(1, note.Note?.Revision);
        Assert.Equal(groupId, note.Note?.GroupId);
        Assert.Equal("Text", note.Note?.Text);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, note.Note?.CreatedAt);

        var first = await client.Pull(0);
        Assert.True(first.Full);
        Assert.Equal(1, first.Cursor);
        Assert.Equal([groupId], first.Groups.Select(g => g.Id));
        Assert.Equal([noteId], first.Notes.Select(n => n.Id));

        var updated = await client.Push(notes: [Changes.Note(noteId, 1, "New title", groupId: groupId)]);
        Assert.Equal(SyncResultStatus.Applied, updated.Notes[0].Status);
        Assert.Equal(2, updated.Notes[0].Note?.Revision);
        Assert.Equal("New title", updated.Notes[0].Note?.Title);

        var second = await client.Pull(first.Cursor);
        Assert.False(second.Full);
        Assert.Equal(2, second.Cursor);
        Assert.Empty(second.Groups);
        var pulled = Assert.Single(second.Notes);
        Assert.Equal("New title", pulled.Title);
        Assert.Equal(2, pulled.Revision);

        var third = await client.Pull(second.Cursor);
        Assert.False(third.Full);
        Assert.Empty(third.Groups);
        Assert.Empty(third.Notes);
    }

    [Fact]
    public async Task Push_Delete_LeavesATombstoneThatOnlyIncrementalPullsReturn()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId, groupId: null, text: "Secret")]);

        var deleted = await client.Push(notes: [Changes.Note(noteId, 1, deleted: true)]);

        var tombstone = deleted.Notes[0].Note;
        Assert.Equal(SyncResultStatus.Applied, deleted.Notes[0].Status);
        Assert.True(tombstone?.Deleted);
        Assert.Equal(2, tombstone?.Revision);
        Assert.Equal("", tombstone?.Title);
        Assert.Null(tombstone?.Text);
        Assert.Null(tombstone?.Items);

        Assert.Empty((await client.Pull(0)).Notes);
        Assert.True(Assert.Single((await client.Pull(1)).Notes).Deleted);

        // Deleting again, or deleting a note the server never had, changes nothing
        var again   = await client.Push(notes: [Changes.Note(noteId, 2, deleted: true)]);
        var missing = await client.Push(notes: [Changes.Note(Guid.CreateVersion7(), deleted: true)]);
        Assert.Equal(2, again.Notes[0].Note?.Revision);
        Assert.Equal(SyncResultStatus.Applied, missing.Notes[0].Status);
        Assert.Null(missing.Notes[0].Note);
        Assert.Equal(2, (await client.Pull(0)).Cursor);
    }

    [Fact]
    public async Task Push_DeletedGroup_MovesItsNotesOutWithTheSameRevision()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var groupId   = Guid.CreateVersion7();
        var edited    = Guid.CreateVersion7();
        var untouched = Guid.CreateVersion7();
        var outside   = Guid.CreateVersion7();
        await client.Push([Changes.Group(groupId, "Work")],
                          [Changes.Note(edited, groupId: groupId), Changes.Note(untouched, groupId: groupId), Changes.Note(outside)]);

        // The note edited in the same push is based on its revision from before the group delete, and still applies
        var result = await client.Push([Changes.Group(groupId, "Work", 1, true)], [Changes.Note(edited, 1, "Edited")]);

        var group = Assert.Single(result.Groups);
        Assert.Equal(SyncResultStatus.Applied, group.Status);
        Assert.True(group.Group?.Deleted);
        Assert.Equal("", group.Group?.Name);
        Assert.Equal(2, group.Group?.Revision);
        var note = Assert.Single(result.Notes);
        Assert.Equal(SyncResultStatus.Applied, note.Status);
        Assert.Equal("Edited", note.Note?.Title);
        Assert.Null(note.Note?.GroupId);
        Assert.Equal(2, note.Note?.Revision);

        var pull = await client.Pull(1);
        Assert.Equal(2, pull.Cursor);
        Assert.True(Assert.Single(pull.Groups).Deleted);
        Assert.Equal(new[] { edited, untouched }.Order(), pull.Notes.Select(n => n.Id).Order());
        Assert.All(pull.Notes,
                   n =>
                   {
                       Assert.Null(n.GroupId);
                       Assert.Equal(2, n.Revision);
                       Assert.False(n.Deleted);
                   });
    }

    [Fact]
    public async Task Push_EditBasedOnATombstone_BringsTheNoteBack()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId)]);
        await client.Push(notes: [Changes.Note(noteId, 1, deleted: true)]);

        var result = await client.Push(notes: [Changes.Note(noteId, 2, "Kept")]);

        Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
        Assert.False(result.Notes[0].Note?.Deleted);
        Assert.Equal("Kept", result.Notes[0].Note?.Title);
        Assert.Equal(3, result.Notes[0].Note?.Revision);
        Assert.Equal([noteId], (await client.Pull(0)).Notes.Select(n => n.Id));
    }

    [Fact]
    public async Task Push_InParallel_GetsDistinctIncreasingRevisions()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var pushes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => client.Push(notes: [Changes.Note(Guid.CreateVersion7())])));

        var revisions = pushes.Select(p => p.Notes[0].Note?.Revision ?? 0).Order().ToList();
        Assert.Equal(Enumerable.Range(1, 20).Select(i => (long) i), revisions);

        var pull = await client.Pull(0);
        Assert.Equal(20, pull.Cursor);
        Assert.Equal(20, pull.Notes.Length);
    }

    [Fact]
    public async Task Push_InvalidChanges_AreRejectedOneByOne()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var duplicate = Guid.CreateVersion7();

        var result = await client.Push([
                                           Changes.Group(Guid.CreateVersion7(), "Valid"),
                                           Changes.Group(Guid.CreateVersion7(), " "),
                                           Changes.Group(Guid.CreateVersion7(), new('x', 101)),
                                           Changes.Group(Guid.CreateVersion7(), "Line\nbreak"),
                                           Changes.Group(Guid.Empty, "Empty id"),
                                           Changes.Group(Guid.CreateVersion7(), "Bad key", sortKey: "a-b"),
                                           Changes.Group(Guid.CreateVersion7(), "No key", sortKey: ""),
                                           Changes.Group(Guid.CreateVersion7(), "Long key", sortKey: new('z', 257))
                                       ],
                                       [
                                           // Empty title and text are fine
                                           Changes.Note(Guid.CreateVersion7(), title: "", text: ""),
                                           Changes.Note(Guid.CreateVersion7(), sortKey: "a-b"),
                                           Changes.Note(Guid.CreateVersion7(), sortKey: ""),
                                           Changes.Note(Guid.CreateVersion7(), sortKey: new('z', 257)),
                                           Changes.Note(Guid.CreateVersion7(), title: new('x', 501)),
                                           Changes.Note(Guid.CreateVersion7(), text: new('x', 100_001)),
                                           Changes.Note(Guid.CreateVersion7(), text: null),
                                           Changes.Note(Guid.CreateVersion7(), type: (NoteType) 5),
                                           Changes.Checklist(Guid.CreateVersion7(), [Changes.Item(duplicate, "1"), Changes.Item(duplicate, "2")]),
                                           Changes.Checklist(Guid.CreateVersion7(), [Changes.Item(Guid.Empty, "Empty id")]),
                                           Changes.Checklist(Guid.CreateVersion7(), [null!]),
                                           Changes.Checklist(Guid.CreateVersion7(), [Changes.Item(Guid.CreateVersion7(), "No children list", children: null!)]),
                                           Changes.Checklist(Guid.CreateVersion7(), [Chain(9)]),
                                           Changes.Checklist(Guid.CreateVersion7(), [Changes.Item(Guid.CreateVersion7(), new('x', 2001))]),
                                           Changes.Checklist(Guid.CreateVersion7(), [.. Enumerable.Range(0, 2001).Select(i => Changes.Item(Guid.CreateVersion7(), i.ToString()))])
                                       ]);

        // A null entry or children list inside a checklist rejects only that change, unlike a null change
        Assert.Equal([SyncResultStatus.Applied, .. Enumerable.Repeat(SyncResultStatus.Rejected, 7)], result.Groups.Select(r => r.Status));
        Assert.Equal([SyncResultStatus.Applied, .. Enumerable.Repeat(SyncResultStatus.Rejected, 14)], result.Notes.Select(r => r.Status));
        Assert.All(result.Groups.Skip(1), r => Assert.Equal(ErrorCodes.Invalid, r.Error));
        Assert.All(result.Notes.Skip(1), r => Assert.Equal(ErrorCodes.Invalid, r.Error));

        // 8 levels deep is the limit
        var limit = await client.Push(notes: [Changes.Checklist(Guid.CreateVersion7(), [Chain(8)])]);
        Assert.Equal(SyncResultStatus.Applied, limit.Notes[0].Status);

        // A checklist entry nested `levels` deep
        static object Chain(int levels)
        {
            var item = Changes.Item(Guid.CreateVersion7(), levels.ToString());
            for (var depth = levels - 1; depth > 0; depth--)
                item = Changes.Item(Guid.CreateVersion7(), depth.ToString(), children: item);

            return item;
        }
    }

    [Fact]
    public async Task Push_MoreThan200Changes_Returns413()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PushRaw([Changes.Group(Guid.CreateVersion7(), "Group")],
                                            [.. Enumerable.Range(0, 200).Select(_ => Changes.Note(Guid.CreateVersion7()))]);

        await response.AssertError(HttpStatusCode.RequestEntityTooLarge, ErrorCodes.TooManyChanges);
        Assert.Equal(SyncResultStatus.Applied, (await client.Push(notes: [.. Enumerable.Range(0, 200).Select(_ => Changes.Note(Guid.CreateVersion7()))])).Notes[199].Status);
    }

    [Fact]
    public async Task Push_NoteInMissingOrDeletedGroup_IsAppliedWithoutAGroup()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var groupId = Guid.CreateVersion7();
        await client.Push([Changes.Group(groupId, "Gone")]);
        await client.Push([Changes.Group(groupId, "Gone", 1, true)]);

        var result = await client.Push(notes: [Changes.Note(Guid.CreateVersion7(), groupId: Guid.CreateVersion7()), Changes.Note(Guid.CreateVersion7(), groupId: groupId)]);

        Assert.All(result.Notes,
                   n =>
                   {
                       Assert.Equal(SyncResultStatus.Applied, n.Status);
                       Assert.Null(n.Note?.GroupId);
                   });
    }

    [Fact]
    public async Task Push_PinAndGroupPlacement_RoundTripAndCountAsChanges()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var groupId = Guid.CreateVersion7();
        var noteId  = Guid.CreateVersion7();

        var created = await client.Push([Changes.Group(groupId, "Work", sortKey: "b", hiddenFromHome: true)], [Changes.Note(noteId, pinned: true)]);

        Assert.Equal("b", created.Groups[0].Group?.SortKey);
        Assert.True(created.Groups[0].Group?.HiddenFromHome);
        Assert.True(created.Notes[0].Note?.Pinned);
        var pulled = await client.Pull(0);
        Assert.Equal(("b", true), (pulled.Groups[0].SortKey, pulled.Groups[0].HiddenFromHome));
        Assert.True(pulled.Notes[0].Pinned);

        // Each field alone is a change
        var moved   = await client.Push([Changes.Group(groupId, "Work", 1, sortKey: "c", hiddenFromHome: true)]);
        var shown   = await client.Push([Changes.Group(groupId, "Work", 2, sortKey: "c")]);
        var unpined = await client.Push(notes: [Changes.Note(noteId, 1)]);
        Assert.Equal((2L, "c"), (moved.Groups[0].Group?.Revision, moved.Groups[0].Group?.SortKey));
        Assert.Equal((3L, false), (shown.Groups[0].Group?.Revision, shown.Groups[0].Group?.HiddenFromHome));
        Assert.Equal((4L, false), (unpined.Notes[0].Note?.Revision, unpined.Notes[0].Note?.Pinned));

        // The same state again changes nothing
        var same = await client.Push([Changes.Group(groupId, "Work", 3, sortKey: "c")], [Changes.Note(noteId, 4)]);
        Assert.Equal(3, same.Groups[0].Group?.Revision);
        Assert.Equal(4, same.Notes[0].Note?.Revision);
        Assert.Equal(4, (await client.Pull(0)).Cursor);

        // A delete needs no valid key, and the tombstone keeps the placement
        var deleted = await client.Push([Changes.Group(groupId, "", 3, true, "")]);
        Assert.Equal(SyncResultStatus.Applied, deleted.Groups[0].Status);
        Assert.Equal("c", deleted.Groups[0].Group?.SortKey);
    }

    [Fact]
    public async Task Push_StaleBaseRevision_ReturnsConflictWithTheServerNote()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId, title: "First")]);
        await client.Push(notes: [Changes.Note(noteId, 1, "Second")]);

        var stale = await client.Push(notes: [Changes.Note(noteId, 1, "Stale")]);

        var result = Assert.Single(stale.Notes);
        Assert.Equal(SyncResultStatus.Conflict, result.Status);
        Assert.Equal("Second", result.Note?.Title);
        Assert.Equal(2, result.Note?.Revision);

        // A create sent again after a lost response conflicts with itself, and the client recognizes the echo
        var resent = await client.Push(notes: [Changes.Note(noteId, title: "Second")]);
        Assert.Equal(SyncResultStatus.Conflict, resent.Notes[0].Status);
        Assert.Equal(2, (await client.Pull(0)).Cursor);
    }

    [Fact]
    public async Task Push_UnchangedNote_KeepsItsRevision()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId)]);

        var result = await client.Push(notes: [Changes.Note(noteId, 1)]);

        Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
        Assert.Equal(1, result.Notes[0].Note?.Revision);
        Assert.Equal(1, (await client.Pull(0)).Cursor);
    }
}