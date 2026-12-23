using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Mcp;
using Notes.API.Models.Responses.Mcp.Enums;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     Sharing notes with other users: the admin owns the notes, "anna" and "bob" get them.
/// </summary>
public class SharingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> AddNote(HttpClient client, string title = "Trip", string text = "Pack the bags", Guid? groupId = null)
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(SyncResultStatus.Applied, (await client.Push(notes: [Changes.Note(id, title: title, text: text, groupId: groupId, sortKey: "a0")])).Notes[0].Status);
        return id;
    }

    /// <summary>
    ///     A note of the owner that Anna has accepted.
    /// </summary>
    private static async Task<(HttpClient Owner, HttpClient Anna, Guid NoteId, Guid AnnaNoteId, uint ShareId)> Share(NotesApiFactory factory, bool canEdit = true)
    {
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId = await AddNote(owner);
        var share  = await owner.Invite(noteId, "anna", canEdit);
        return (owner, others[0], noteId, await others[0].AcceptInvitation(), share.Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task End_LeavesTheNote_UntilTheRecipientAdoptsIt(bool delete)
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, shareId) = await Share(factory, false);
        await owner.EditText(noteId, "Last words");

        if (delete)
            Assert.Equal(SyncResultStatus.Applied, (await owner.Push(notes: [Changes.Note(noteId, (await owner.GetNote(noteId)).Revision, deleted: true)])).Notes[0].Status);
        else
        {
            await owner.StopSharing(shareId);
            Assert.Null((await owner.GetNote(noteId)).Sharing);
        }

        Assert.Empty((await owner.GetShares()).People);
        var note = await anna.GetNote(annaNoteId);
        Assert.Equal(("Last words", true, false, "admin"), (note.Text, note.SharedBy!.Ended, note.SharedBy.CanEdit, note.SharedBy.UserName));

        var notice = Assert.Single((await anna.Pull(0)).Notices);
        Assert.Equal((NoticeKind.ShareEnded, "admin", "Trip", annaNoteId), (notice.Kind, notice.UserName, notice.NoteTitle, notice.NoteId!.Value));
        Assert.Equal(delete
                         ? ShareEndReason.Deleted
                         : ShareEndReason.Stopped,
                     notice.EndReason);

        // Still read-only until she decides
        Assert.Equal(SyncResultStatus.Conflict, (await anna.EditText(annaNoteId, "Mine")).Status);

        Assert.Equal(HttpStatusCode.NoContent, (await anna.Adopt(annaNoteId)).StatusCode);
        Assert.Null((await anna.GetNote(annaNoteId)).SharedBy);
        Assert.Empty((await anna.Pull(0)).Notices);
        Assert.Equal(SyncResultStatus.Applied, (await anna.EditText(annaNoteId, "Mine")).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await anna.Adopt(annaNoteId)).StatusCode);

        // The owner hears of none of it, and she can share it now
        Assert.DoesNotContain(NoticeKind.ShareLeft, await owner.GetNoticeKinds());
        await anna.Invite(annaNoteId, "admin");
    }

    private static async Task<uint> GetUserId(NotesApiFactory factory, string userName)
    {
        await using var db = factory.CreateDbContext();
        return await db.Users.Where(u => u.UserName == userName).Select(u => u.Id).SingleAsync(Ct);
    }

    [Fact]
    public async Task Accept_AddsANoteOfTheirOwn_AndTellsTheOwner()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var groupId = Guid.CreateVersion7();
        await owner.Push([Changes.Group(groupId, "Secret group")]);

        var noteId = await AddNote(owner, groupId: groupId);
        var own    = await AddNote(others[0], "Own");
        var share  = await owner.Invite(noteId, "anna", expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddDays(1));

        var annaNoteId = await others[0].AcceptInvitation();
        var pull       = await others[0].Pull(0);
        var note       = pull.Notes.Single(n => n.Id == annaNoteId);

        // On top of her notes, with nothing of the owner's side
        Assert.NotEqual(noteId, annaNoteId);
        Assert.Equal(("Trip", "Pack the bags", null, false), (note.Title, note.Text, note.GroupId, note.Pinned));
        Assert.True(string.CompareOrdinal(note.SortKey, pull.Notes.Single(n => n.Id == own).SortKey) < 0);
        Assert.Equal(("admin", true, false), (note.SharedBy!.UserName, note.SharedBy.CanEdit, note.SharedBy.Ended));
        Assert.Null(note.Sharing);
        Assert.Empty(pull.Notices);

        // Accepted ones have no end any more
        var accepted = Assert.Single((await owner.GetShares()).People);
        Assert.Equal((share.Id, "anna", true, null), (accepted.Id, accepted.UserName, accepted.Accepted, accepted.ExpiresAt));

        var notice = Assert.Single((await owner.Pull(0)).Notices);
        Assert.Equal((NoticeKind.ShareAccepted, "anna", "Trip", noteId), (notice.Kind, notice.UserName, notice.NoteTitle, notice.NoteId!.Value));

        // Only once
        await (await others[0].AnswerInvitation(share.Id, "Accept")).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);
    }

    [Fact]
    public async Task Adopt_NeedsAnEndedNote()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory);
        await (await anna.Adopt(annaNoteId)).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await (await owner.Adopt(annaNoteId)).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        // The sharing goes on
        await owner.EditText(noteId, "Changed");
        Assert.Equal("Changed", (await anna.GetNote(annaNoteId)).Text);
    }

    [Fact]
    public async Task AiApp_IsToldWhereANoteComesFrom_AndCantChangeAReadOnlyOne()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, shareId) = await Share(factory, false);
        await using var session = await McpSession.Connect(factory, anna);

        var note = await session.Call<NoteResponse>("get_note", new { noteId = annaNoteId });
        Assert.Equal(("admin", true, true), (note.SharedBy, note.ReadOnly, note.SharedWithOthers));
        Assert.Equal("admin", Assert.Single((await session.Call<NoteListResponse>("search_notes")).Notes).SharedBy);

        foreach (var (tool, arguments) in new (string, object)[]
                 {
                     ("replace_in_note", new
                         {
                             noteId  = annaNoteId,
                             oldText = "bags",
                             newText = "car"
                         }),
                     ("update_note", new
                         {
                             noteId   = annaNoteId,
                             revision = note.Revision,
                             text     = "Changed"
                         }),
                     ("update_note", new
                         {
                             noteId   = annaNoteId,
                             revision = note.Revision,
                             title    = "Changed"
                         })
                 })
            Assert.Contains("read-only", await session.CallError(tool, arguments));

        // Its place is hers
        await session.Change("organize_note",
                             new
                             {
                                 noteId = annaNoteId,
                                 pinned = true
                             });

        Assert.True((await anna.GetNote(annaNoteId)).Pinned);
        Assert.Equal("Pack the bags", (await owner.GetNote(noteId)).Text);

        // With the right to edit its changes reach the owner, under Anna's name
        await owner.UpdateShare(shareId, true);
        await session.Change("replace_in_note",
                             new
                             {
                                 noteId  = annaNoteId,
                                 oldText = "bags",
                                 newText = "car"
                             });

        Assert.Equal("Pack the car", (await owner.GetNote(noteId)).Text);
        Assert.Equal("anna", (await owner.PullHistory()).Versions.MaxBy(v => v.Id)!.AuthorName);
        Assert.Null((await session.Call<NoteResponse>("get_note", new { noteId = annaNoteId })).ReadOnly);
    }

    [Fact]
    public async Task AiApp_OfTheOwner_KnowsThatOthersSeeItsChanges()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _, noteId, _, _) = await Share(factory);
        var             own     = await AddNote(owner);
        await using var session = await McpSession.Connect(factory, owner);

        var note = await session.Call<NoteResponse>("get_note", new { noteId });
        Assert.Equal((null, null, true), (note.SharedBy, note.ReadOnly, note.SharedWithOthers));
        Assert.Null((await session.Call<NoteResponse>("get_note", new { noteId = own })).SharedWithOthers);
    }

    [Fact]
    public async Task AiApp_RestoresOnlyThePlaceOfAReadOnlyNote()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory, false);
        await owner.EditText(noteId, "New plan", "New title");
        await using var session = await McpSession.Connect(factory, anna);
        await session.Change("organize_note",
                             new
                             {
                                 noteId = annaNoteId,
                                 pinned = true
                             });

        // The version of the owner names them instead of a device
        var versions = (await session.Call<VersionListResponse>("list_versions", new { noteId = annaNoteId })).Versions;
        Assert.Equal("admin (another user)", versions.Single(v => v.Kind is VersionKind.Edited && v.Changed!.Contains(NotePart.Body)).Device);

        var created  = versions.Single(v => v.Kind is VersionKind.Created);
        var restored = await session.Call<NoteRestoredResponse>("restore_version", new { versionId = created.VersionId });
        Assert.Equal(2, restored.LeftOut!.Count(l => l.Contains("read-only")));

        var note = await anna.GetNote(annaNoteId);
        Assert.Equal(("New title", "New plan", false), (note.Title, note.Text, note.Pinned));
    }

    [Fact]
    public async Task Changes_WakeThePagesOfTheOthers()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var noteId = await AddNote(owner);

        using var anna = await EventStream.Open(others[0]);
        using var bob  = await EventStream.Open(others[1]);
        await anna.Next();
        await bob.Next();

        await owner.Invite(noteId, "anna");
        await anna.Next();
        await others[0].AcceptInvitation();
        await anna.Next();

        await owner.EditText(noteId, "Changed");
        Assert.Equal((await others[0].Pull(0)).Cursor, await anna.Next());
        Assert.True(await bob.IsSilent());
    }

    [Fact]
    public async Task Decline_RemovesIt_AndTellsTheOwnerUnderTheNameTheyTyped()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId = await AddNote(owner);
        var share  = await owner.Invite(noteId, "Anna");
        Assert.Equal(HttpStatusCode.NoContent,
                     (await others[0]
                         .PutJson("/api/Account/UserName",
                                  new
                                  {
                                      newUserName = "anna2",
                                      password    = "anna-password"
                                  })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await others[0].AnswerInvitation(share.Id, "Decline")).StatusCode);

        var pull = await others[0].Pull(0);
        Assert.Empty(pull.Notices);
        Assert.Empty(pull.Notes);
        Assert.Empty((await owner.GetShares()).People);
        Assert.Null((await owner.GetNote(noteId)).Sharing);

        var notice = Assert.Single((await owner.Pull(0)).Notices);
        Assert.Equal((NoticeKind.ShareDeclined, "Anna"), (notice.Kind, notice.UserName));
    }

    [Fact]
    public async Task Delete_AndRestoreByTheOwner_IsNoLongerShared()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory);
        await owner.Push(notes: [Changes.Note(noteId, (await owner.GetNote(noteId)).Revision, deleted: true)]);
        var tombstone = (await owner.Pull(1)).Notes.Single(n => n.Id == noteId);
        await owner.Push(notes: [Changes.Note(noteId, tombstone.Revision, text: "Back")]);

        Assert.Null((await owner.GetNote(noteId)).Sharing);
        Assert.Equal("Pack the bags", (await anna.GetNote(annaNoteId)).Text);
    }

    [Fact]
    public async Task Delete_ByTheRecipient_TellsTheOwner_AndKeepsTheirNote()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory);
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await anna.Push(notes: [Changes.Note(annaNoteId, (await anna.GetNote(annaNoteId)).Revision, deleted: true)]);

        var note = await owner.GetNote(noteId);
        Assert.Equal(("Pack the bags", null), (note.Text, note.Sharing));
        Assert.Empty((await owner.GetShares()).People);

        var notice = (await owner.Pull(0)).Notices[0];
        Assert.Equal((NoticeKind.ShareLeft, "anna", "Trip", noteId), (notice.Kind, notice.UserName, notice.NoteTitle, notice.NoteId!.Value));

        // The owner's later edits don't bring it back
        await owner.EditText(noteId, "Changed");
        Assert.DoesNotContain((await anna.Pull(0)).Notes, n => n.Id == annaNoteId);

        // Restoring it makes a note of her own
        var tombstone = (await anna.Pull(1)).Notes.Single(n => n.Id == annaNoteId);
        Assert.True(tombstone.Deleted);
        Assert.Null(tombstone.SharedBy);
        await anna.Push(notes: [Changes.Note(annaNoteId, tombstone.Revision, text: "Pack the bags")]);
        Assert.Null((await anna.GetNote(annaNoteId)).SharedBy);
    }

    [Fact]
    public async Task Delete_OfASharedNote_WinsAgainstAnotherEdit()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory);
        var before = await owner.GetNote(noteId);
        await anna.EditText(annaNoteId, "Still typing");

        Assert.Equal(SyncResultStatus.Applied, (await owner.Push(notes: [Changes.Note(noteId, before.Revision, deleted: true)])).Notes[0].Status);
        var note = await anna.GetNote(annaNoteId);
        Assert.Equal(("Still typing", true), (note.Text, note.SharedBy!.Ended));

        // A note that isn't shared keeps the old rule: the edit wins
        var own     = await AddNote(owner);
        var ownNote = await owner.GetNote(own);
        await owner.EditText(own, "Edited elsewhere");
        Assert.Equal(SyncResultStatus.Conflict, (await owner.Push(notes: [Changes.Note(own, ownNote.Revision, deleted: true)])).Notes[0].Status);
    }

    [Fact]
    public async Task DeletingTheOwner_LeavesTheNoteToTheRecipient()
    {
        await using var factory = new NotesApiFactory();
        var (admin, others) = await factory.LoginUsers("anna", "bob");
        var noteId = await AddNote(others[1]);
        await others[1].Invite(noteId, "anna");
        await others[1].Invite(noteId, "admin");
        var annaNoteId = await others[0].AcceptInvitation();

        var userId = await GetUserId(factory, "bob");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.Delete($"/api/Admin/Users/{userId}")).StatusCode);

        var pull = await others[0].Pull(0);
        var note = pull.Notes.Single(n => n.Id == annaNoteId);
        Assert.Equal(("Pack the bags", true, "bob"), (note.Text, note.SharedBy!.Ended, note.SharedBy.UserName));
        Assert.Equal((NoticeKind.ShareEnded, ShareEndReason.AccountDeleted), (Assert.Single(pull.Notices).Kind, pull.Notices[0].EndReason!.Value));
        Assert.Equal(HttpStatusCode.NoContent, (await others[0].Adopt(annaNoteId)).StatusCode);

        // The open invitation is gone
        Assert.Empty((await admin.Pull(0)).Notices);
    }

    [Fact]
    public async Task DeletingTheRecipient_TellsTheOwner()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, _, _) = await Share(factory);
        var waiting = await AddNote(owner, "Waiting");
        await owner.Invite(waiting, "anna");
        await anna.Pull(0);
        factory.Clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Delete($"/api/Admin/Users/{await GetUserId(factory, "anna")}")).StatusCode);
        Assert.Null((await owner.GetNote(noteId)).Sharing);
        Assert.Equal(NoticeKind.ShareLeft, (await owner.GetNoticeKinds())[0]);

        // An open invitation shows nothing, as for a name that never existed
        Assert.Equal((waiting, false), (Assert.Single((await owner.GetShares()).People).NoteId, (await owner.GetShares()).People[0].Accepted));
    }

    [Fact]
    public async Task DismissingAnInvitation_DeclinesIt()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        await owner.Invite(await AddNote(owner), "anna");
        var notice = Assert.Single((await others[0].Pull(0)).Notices);

        Assert.Equal(HttpStatusCode.NoContent, (await others[0].PostJson("/api/Account/Notices/Read", new { ids = new[] { notice.Id } })).StatusCode);
        Assert.True(Assert.Single((await others[0].Pull(0)).Notices).Read);

        Assert.Equal(HttpStatusCode.NoContent, (await others[0].PostJson($"/api/Account/Notices/{notice.Id}/Seen")).StatusCode);
        Assert.Empty((await others[0].Pull(0)).Notices);
        Assert.Equal([NoticeKind.ShareDeclined], await owner.GetNoticeKinds());
    }

    [Fact]
    public async Task DismissingTheEnd_KeepsTheNoteAsItIs()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, _, annaNoteId, shareId) = await Share(factory);
        await owner.StopSharing(shareId);
        var notice = Assert.Single((await anna.Pull(0)).Notices);
        Assert.Equal(HttpStatusCode.NoContent, (await anna.PostJson($"/api/Account/Notices/{notice.Id}/Seen")).StatusCode);

        var pull = await anna.Pull(0);
        Assert.Empty(pull.Notices);
        Assert.True(pull.Notes.Single(n => n.Id == annaNoteId).SharedBy!.Ended);
        Assert.Equal(HttpStatusCode.NoContent, (await anna.Adopt(annaNoteId)).StatusCode);
    }

    [Fact]
    public async Task Edit_WithAnOutdatedRevision_ConflictsWithTheOtherSidesText()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory);
        var before = await owner.GetNote(noteId);
        await anna.EditText(annaNoteId, "Anna's text");

        var result = Assert.Single((await owner.Push(notes: [Changes.Note(noteId, before.Revision, text: "Mine")])).Notes);
        Assert.Equal((SyncResultStatus.Conflict, "Anna's text"), (result.Status, result.Note!.Text));
        Assert.Equal("Anna's text", (await anna.GetNote(annaNoteId)).Text);
    }

    [Fact]
    public async Task Edits_OfAnyone_ReachEveryone()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var noteId = await AddNote(owner);
        await owner.Invite(noteId, "anna");
        await owner.Invite(noteId, "bob");

        (HttpClient Client, Guid Id)[] sides = [(owner, noteId), (others[0], await others[0].AcceptInvitation()), (others[1], await others[1].AcceptInvitation())];
        for (var i = 0; i < 6; i++)
        {
            var (client, id) = sides[i % 3];
            Assert.Equal(SyncResultStatus.Applied, (await client.EditText(id, $"Text {i}", $"Title {i}")).Status);
            foreach (var side in sides)
            {
                var note = await side.Client.GetNote(side.Id);
                Assert.Equal(($"Title {i}", $"Text {i}"), (note.Title, note.Text));
            }
        }

        // A checklist: another type, entries with their ids, order, ticks and nesting
        Guid[] entries = [Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7()];
        await others[1]
           .Push(notes:
            [
                Changes.Checklist(sides[2].Id,
                                  [Changes.Item(entries[0], "Tent", true, false, Changes.Item(entries[1], "Pegs")), Changes.Item(entries[2], "Stove")],
                                  (await others[1].GetNote(sides[2].Id)).Revision)
            ]);

        var expected = JsonSerializer.Serialize((await others[1].GetNote(sides[2].Id)).Items);
        foreach (var side in sides)
            Assert.Equal(expected, JsonSerializer.Serialize((await side.Client.GetNote(side.Id)).Items));

        await using var db = factory.CreateDbContext();
        Assert.Equal(9, await db.NoteEntries.CountAsync(Ct));
    }

    [Fact]
    public async Task End_KeepsTheRightToEdit_ForTheRecipientsOwnCopy()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, shareId) = await Share(factory);
        await owner.StopSharing(shareId);

        Assert.Equal(SyncResultStatus.Applied, (await anna.EditText(annaNoteId, "Mine now")).Status);
        await owner.EditText(noteId, "Mine too");
        Assert.Equal("Mine now", (await anna.GetNote(annaNoteId)).Text);
        Assert.Equal("Mine too", (await owner.GetNote(noteId)).Text);
    }

    [Fact]
    public async Task GroupPinOrderAndCollapsing_StayWithEachSide()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var    anna    = others[0];
        var    noteId  = Guid.CreateVersion7();
        var    groupId = Guid.CreateVersion7();
        Guid[] ids     = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        await owner.Push(notes: [Changes.Checklist(noteId, [Changes.Item(ids[0], "Tent", false, false, Changes.Item(ids[1], "Pegs"))])]);
        await owner.Invite(noteId, "anna");
        var annaNoteId = await anna.AcceptInvitation();
        var ownerNote  = await owner.GetNote(noteId);

        await anna.Push([Changes.Group(groupId, "Anna's")]);
        await anna.Push(notes:
        [
            Changes.Checklist(annaNoteId,
                              [Changes.Item(ids[0], "Tent", false, true, Changes.Item(ids[1], "Pegs"))],
                              (await anna.GetNote(annaNoteId)).Revision,
                              sortKey: "z",
                              pinned: true,
                              groupId: groupId)
        ]);

        // The owner's note is untouched, its revision included
        Assert.Equal(JsonSerializer.Serialize(ownerNote), JsonSerializer.Serialize(await owner.GetNote(noteId)));

        // And hers keeps all of that when the content changes
        await owner.Push(notes: [Changes.Checklist(noteId, [Changes.Item(ids[0], "Big tent", false, false, Changes.Item(ids[1], "Pegs", true))], ownerNote.Revision)]);
        var note = await anna.GetNote(annaNoteId);
        Assert.Equal((groupId, true, "z"), (note.GroupId!.Value, note.Pinned, note.SortKey));
        var entry = Assert.Single(note.Items!);
        Assert.Equal(("Big tent", true, true), (entry.Text, entry.Collapsed, entry.Children[0].Checked));
    }

    [Fact]
    public async Task History_BeginsWithAccepting_AndNamesTheOther()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, _) = await Share(factory);
        await owner.EditText(noteId, "By the owner");
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await owner.EditText(noteId, "By the owner again");
        await anna.EditText(annaNoteId, "By Anna");

        // Hers: accepted, then the owner's two edits as one, then her own
        var history  = await anna.PullHistory();
        var versions = history.Versions.OrderBy(v => v.Id).ToArray();
        Assert.Equal([null, "admin", null], versions.Select(v => v.AuthorName));
        Assert.Equal([VersionChangeKind.Created, VersionChangeKind.Edited, VersionChangeKind.Edited], versions.Select(v => history.Notes.Single(n => n.VersionId == v.Id).Kind));

        var others = history.Notes.Single(n => n.VersionId == versions[1].Id);
        Assert.Equal(("Pack the bags", "By the owner again"), (others.Before!.Text, others.After!.Text));

        // Nothing about the owner's device
        Assert.Equal((null, null, null), (versions[1].SessionKind, versions[1].DeviceName, versions[1].UserAgent));

        // The owner's own history has hers under her name
        var ownHistory = await owner.PullHistory();
        Assert.Equal("anna", ownHistory.Versions.MaxBy(v => v.Id)!.AuthorName);
        Assert.All(ownHistory.Notes, n => Assert.Equal(noteId, n.NoteId));
    }

    [Fact]
    public async Task Ignore_HidesEveryInvitation_WithoutTellingTheOwner()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var share = await owner.Invite(await AddNote(owner), "anna");
        await owner.Invite(await AddNote(owner), "anna");
        var cursor = (await owner.Pull(0)).Cursor;

        Assert.Equal(HttpStatusCode.NoContent, (await others[0].AnswerInvitation(share.Id, "Ignore")).StatusCode);
        Assert.Empty((await others[0].Pull(0)).Notices);

        // The owner sees nothing of it, not even a new revision
        Assert.Equal(cursor, (await owner.Pull(0)).Cursor);
        Assert.Equal([false, false], (await owner.GetShares()).People.Select(p => p.Accepted));

        // Later ones don't arrive either, until she stops ignoring them
        await owner.Invite(await AddNote(owner), "anna");
        Assert.Empty((await others[0].Pull(0)).Notices);

        var ignored = Assert.Single((await others[0].GetShares()).Ignored);
        Assert.Equal("admin", ignored.UserName);
        await (await owner.Delete($"/api/Shares/Ignored/{ignored.Id}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.NoContent, (await others[0].Delete($"/api/Shares/Ignored/{ignored.Id}")).StatusCode);

        await owner.Invite(await AddNote(owner), "anna");
        Assert.Single((await others[0].Pull(0)).Notices);
    }

    [Fact]
    public async Task Invitation_CanBeWithdrawn_ChangedAndAnsweredOnlyByItsRecipient()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var share = await owner.Invite(await AddNote(owner), "anna");

        foreach (var answer in new[] { "Accept", "Decline", "Ignore" })
            await (await others[1].AnswerInvitation(share.Id, answer)).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);

        await (await others[1].UpdateShare(share.Id, true)).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);
        await (await others[0].Delete($"/api/Shares/People/{share.Id}")).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);

        var expiresAt = factory.Clock.GetUtcNow().UtcDateTime.AddHours(5);
        Assert.Equal(HttpStatusCode.OK, (await owner.UpdateShare(share.Id, false, expiresAt)).StatusCode);
        var notice = Assert.Single((await others[0].Pull(0)).Notices);
        Assert.Equal((false, expiresAt), (notice.CanEdit, notice.ExpiresAt!.Value));

        await owner.StopSharing(share.Id);
        Assert.Empty((await others[0].Pull(0)).Notices);
        await (await others[0].AnswerInvitation(share.Id, "Accept")).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);
    }

    [Fact]
    public async Task Invitation_WhoseTimeIsOver_CantBeAnswered_OthersLastForever()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var ending  = await owner.Invite(await AddNote(owner), "anna", expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddHours(1));
        var lasting = await owner.Invite(await AddNote(owner), "anna");

        factory.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(lasting.Id, Assert.Single((await others[0].Pull(0)).Notices).ShareId);
        Assert.Equal(lasting.Id, Assert.Single((await owner.GetShares()).People).Id);
        await (await others[0].AnswerInvitation(ending.Id, "Accept")).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);
        await (await owner.UpdateShare(ending.Id, true)).AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);

        factory.Clock.Advance(TimeSpan.FromDays(28));
        Assert.Single((await others[0].Pull(0)).Notices);
    }

    [Fact]
    public async Task Invite_AfterStopping_StartsANewNote()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, shareId) = await Share(factory);
        await owner.StopSharing(shareId);
        await owner.Invite(noteId, "anna");
        var second = await anna.AcceptInvitation();
        Assert.NotEqual(annaNoteId, second);

        await owner.EditText(noteId, "Changed");
        Assert.Equal("Changed", (await anna.GetNote(second)).Text);
        Assert.Equal("Pack the bags", (await anna.GetNote(annaNoteId)).Text);
    }

    [Fact]
    public async Task Invite_AnswersTheSame_WhetherTheNameExistsOrNot()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var first = await AddNote(owner);
        var ids   = new[] { await AddNote(owner), await AddNote(owner), await AddNote(owner) };

        // Bob ignores the owner
        await owner.Invite(first, "bob");
        var invitation = (await others[1].Pull(0)).Notices.Single();
        Assert.Equal(HttpStatusCode.NoContent, (await others[1].AnswerInvitation(invitation.ShareId!.Value, "Ignore")).StatusCode);

        var answers = new List<(string Answer, long Revisions, string Listed)>();
        foreach (var (noteId, name) in ids.Zip(["anna", "bobb", "bob"]))
        {
            var before   = (await owner.Pull(0)).Cursor;
            var response = await owner.InviteRaw(noteId, name);
            var body     = await response.Content.ReadAsStringAsync(Ct);
            var share    = JsonSerializer.Deserialize<JsonElement>(body).GetProperty("id").GetUInt32();
            var listed   = JsonSerializer.Serialize((await owner.GetShares()).People.Single(p => p.Id == share));

            answers.Add((Hide(body), (await owner.Pull(0)).Cursor - before, Hide(listed)));
            continue;

            string Hide(string json)
                => json.Replace(noteId.ToString(), "note").Replace($"\"{name}\"", "name").Replace($":{share},", ":id,");
        }

        Assert.Single(answers.Distinct());

        // Only Anna's arrived
        Assert.Equal([NoticeKind.ShareInvited], await others[0].GetNoticeKinds());
        Assert.Empty(await others[1].GetNoticeKinds());

        // The same again for a second invitation to the same name
        foreach (var (noteId, name) in ids.Zip(["ANNA", "Bobb", "BOB"]))
            await (await owner.InviteRaw(noteId, name)).AssertError(HttpStatusCode.Conflict, ErrorCodes.AlreadyShared);
    }

    [Fact]
    public async Task Invite_ArrivesAsANotice_AndIsShownAsWaiting()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId    = await AddNote(owner);
        var expiresAt = factory.Clock.GetUtcNow().UtcDateTime.AddDays(7);
        var share     = await owner.Invite(noteId, " Anna ", false, expiresAt);

        Assert.Equal(("Anna", false, false, expiresAt), (share.UserName, share.CanEdit, share.Accepted, share.ExpiresAt!.Value));
        Assert.Equal(share.Id, Assert.Single((await owner.GetShares()).People).Id);
        Assert.Equal(NoteSharing.People, (await owner.GetNote(noteId)).Sharing);

        var pull   = await others[0].Pull(0);
        var notice = Assert.Single(pull.Notices);
        Assert.Equal((NoticeKind.ShareInvited, "admin", "Trip", false, expiresAt, share.Id), (notice.Kind, notice.UserName, notice.NoteTitle, notice.CanEdit, notice.ExpiresAt!.Value, notice.ShareId!.Value));
        Assert.Null(notice.NoteId);

        // Nothing of the note itself before it is accepted
        Assert.Empty(pull.Notes);
        Assert.Empty((await others[0].GetShares()).People);
    }

    [Fact]
    public async Task Invite_IsLimitedPerUser()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId = await AddNote(owner);
        for (var i = 0; i < 10; i++)
            await owner.Invite(noteId, $"nobody{i}");

        await (await owner.InviteRaw(noteId, "nobody10")).AssertError(HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);

        // Not for the others
        await others[0].Invite(await AddNote(others[0]), "admin");
    }

    [Fact]
    public async Task Invite_RefusesWhatTheOwnerCanSeeAnyway()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { ["Sharing:MaxPeoplePerNote"] = "2" });
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId = await AddNote(owner);

        await (await owner.InviteRaw(noteId, "ADMIN")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.ShareWithSelf);
        await (await owner.InviteRaw(noteId, " ")).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        await (await owner.InviteRaw(noteId, "anna", expiresAt: factory.Clock.GetUtcNow().UtcDateTime)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        await (await owner.InviteRaw(Guid.CreateVersion7(), "anna")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        // Someone else's note doesn't exist
        await (await others[0].InviteRaw(noteId, "bob")).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);

        await owner.Invite(noteId, "anna", expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddHours(1));
        await owner.Invite(noteId, "nobody");
        await (await owner.InviteRaw(noteId, "bob")).AssertError(HttpStatusCode.Conflict, ErrorCodes.TooManyShares);

        // An invitation whose time is over makes room, also before the maintenance runs
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await owner.Invite(noteId, "bob");
        Assert.Equal(["nobody", "bob"], (await owner.GetShares()).People.Select(p => p.UserName));
        Assert.Empty((await others[0].Pull(0)).Notices);
    }

    [Fact]
    public async Task Invite_ToANameThatIsTakenLater_NeverArrives()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await factory.LoginUsers();
        await owner.Invite(await AddNote(owner), "anna");

        await owner.CreateUser("anna", "anna-password");
        var anna = factory.CreateApiClient();
        await anna.Login("anna", "anna-password");
        Assert.Empty((await anna.Pull(0)).Notices);
    }

    [Fact]
    public async Task LogItOut_EndsWhatTheDeviceShared()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var own    = await AddNote(owner, "Own");
        var stolen = await AddNote(owner, "Stolen");
        await owner.Invite(own, "anna");
        await others[0].AcceptInvitation();

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var stranger = factory.CreateApiClient();
        await stranger.LoginAsAdmin();
        await stranger.Invite(stolen, "anna");
        await stranger.Invite(own, "nobody");
        var annaNoteId = await others[0].AcceptInvitation();

        var notice = (await owner.Pull(0)).Notices.Single(n => n.Kind is NoticeKind.NewLogin);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostJson($"/api/Account/Notices/{notice.Id}/LogOut")).StatusCode);

        // Only the owner's own sharing is left
        Assert.Equal((own, "anna"), (Assert.Single((await owner.GetShares()).People).NoteId, (await owner.GetShares()).People[0].UserName));
        Assert.True((await others[0].GetNote(annaNoteId)).SharedBy!.Ended);
        await (await stranger.InviteRaw(own, "anna")).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Maintenance_DeletesOnlyInvitationsWhoseTimeIsOver()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var ending  = await AddNote(owner);
        var lasting = await AddNote(owner);
        await owner.Invite(ending, "anna", expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddDays(7));
        await owner.Invite(ending, "nobody", expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddDays(7));
        await owner.Invite(lasting, "anna");
        var cursors = ((await owner.Pull(0)).Cursor, (await others[0].Pull(0)).Cursor);

        factory.Clock.Advance(TimeSpan.FromDays(7));
        await Run(factory);

        // Both sides hear of it, and the note is no longer shared
        var ownerPull = await owner.Pull(cursors.Item1);
        Assert.Equal((ending, null), (Assert.Single(ownerPull.Notes).Id, ownerPull.Notes[0].Sharing));
        Assert.True((await others[0].Pull(0)).Cursor > cursors.Item2);
        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(lasting, Assert.Single(db.Shares.ToList()).NoteId);
            Assert.Equal(NoticeKind.ShareInvited, Assert.Single(db.Notices.ToList()).Kind);
        }

        // One without an end is still there after more than a year, and other notices aren't
        for (var i = 0; i < 14; i++)
        {
            factory.Clock.Advance(TimeSpan.FromDays(28));
            await owner.Pull(0);
            await others[0].Pull(0);
        }

        await Run(factory);
        Assert.Single((await owner.GetShares()).People);
        await others[0].AcceptInvitation();
        Assert.Contains(NoticeKind.ShareAccepted, await owner.GetNoticeKinds());

        for (var i = 0; i < 4; i++)
        {
            factory.Clock.Advance(TimeSpan.FromDays(28));
            await owner.Pull(0);
        }

        await Run(factory);
        Assert.Empty(await owner.GetNoticeKinds());
        Assert.True(Assert.Single((await owner.GetShares()).People).Accepted);

        static Task Run(NotesApiFactory factory)
            => factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
    }

    [Fact]
    public async Task Notices_AreSeenAndDismissedOnNewDevicesToo()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, _, _, _) = await Share(factory);
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var second = factory.CreateApiClient();
        await second.LoginAsAdmin();

        // The login's own notice isn't for the new device, and what others did is
        var notice = Assert.Single((await second.Pull(0)).Notices);
        Assert.Equal(NoticeKind.ShareAccepted, notice.Kind);
        Assert.Equal(HttpStatusCode.NoContent, (await second.PostJson($"/api/Account/Notices/{notice.Id}/Seen")).StatusCode);
        Assert.Equal([NoticeKind.NewLogin], await owner.GetNoticeKinds());
        Assert.Empty(await anna.GetNoticeKinds());
    }

    [Fact]
    public async Task Notices_OfSharing_DontCrowdOutALogin()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await factory.LoginUsers();
        await AddNote(owner);
        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        await factory.CreateApiClient().LoginAsAdmin();

        await using (var db = factory.CreateDbContext())
        {
            var now = factory.Clock.GetUtcNow().UtcDateTime.AddMinutes(1);
            db.Notices.AddRange(Enumerable.Range(0, 150)
                                          .Select(i => new NoticeDbo
                                           {
                                               UserId    = 1,
                                               Kind      = NoticeKind.ShareLeft,
                                               CreatedAt = now,
                                               UpdatedAt = now,
                                               UserName  = $"user{i}",
                                               NoteTitle = ""
                                           }));

            await db.SaveChangesAsync(Ct);
        }

        var kinds = await owner.GetNoticeKinds();
        Assert.Equal(101, kinds.Length);
        Assert.Equal(NoticeKind.NewLogin, kinds[^1]);
    }

    [Fact]
    public async Task OtherPeoplesIds_AreNeverTold()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var groupId = Guid.CreateVersion7();
        await owner.Push([Changes.Group(groupId, "Secret group")]);
        var noteId = await AddNote(owner, "Before sharing", groupId: groupId);
        await owner.EditText(noteId, "Pack the bags", "Trip");
        await owner.Invite(noteId, "anna");
        var annaNoteId = await others[0].AcceptInvitation();
        await owner.EditText(noteId, "Changed");
        await owner.StopSharing((await owner.GetShares()).People[0].Id);

        // Everything that she can load
        var all = string.Concat(await Task.WhenAll(new[] { "/api/Sync?since=0", "/api/History?since=0", "/api/Shares" }.Select(async url => await (await others[0].Get(url)).Content.ReadAsStringAsync(Ct))));
        Assert.Contains(annaNoteId.ToString(), all);
        foreach (var secret in new[] { noteId.ToString(), groupId.ToString(), "Secret group", "Before sharing" })
            Assert.DoesNotContain(secret, all);
    }

    [Fact]
    public async Task ReadOnly_RefusesContent_AndTakesTheRest()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, noteId, annaNoteId, shareId) = await Share(factory, false);
        var note = await anna.GetNote(annaNoteId);
        Assert.False(note.SharedBy!.CanEdit);

        var refused = await anna.EditText(annaNoteId, "Changed");
        Assert.Equal((SyncResultStatus.Conflict, "Pack the bags"), (refused.Status, refused.Note!.Text));

        // The pin alone is hers
        var pinned = Assert.Single((await anna.Push(notes:
                                       [
                                           Changes.Note(annaNoteId,
                                                        note.Revision,
                                                        note.Title,
                                                        note.Text,
                                                        sortKey: note.SortKey,
                                                        pinned: true)
                                       ])).Notes);

        Assert.Equal((SyncResultStatus.Applied, true), (pinned.Status, pinned.Note!.Pinned));

        // The owner's edits arrive
        await owner.EditText(noteId, "New plan");
        Assert.Equal("New plan", (await anna.GetNote(annaNoteId)).Text);

        // The right can change after the note was accepted, and she is told by a new revision
        var cursor = (await anna.Pull(0)).Cursor;
        Assert.Equal(HttpStatusCode.OK, (await owner.UpdateShare(shareId, true)).StatusCode);
        Assert.True(Assert.Single((await anna.Pull(cursor)).Notes).SharedBy!.CanEdit);
        Assert.Equal(SyncResultStatus.Applied, (await anna.EditText(annaNoteId, "Changed")).Status);
        Assert.Equal("Changed", (await owner.GetNote(noteId)).Text);
    }

    [Fact]
    public async Task ReceivedNote_CantBeSharedOn()
    {
        await using var factory = new NotesApiFactory();
        var (_, anna, _, annaNoteId, _) = await Share(factory);
        await (await anna.InviteRaw(annaNoteId, "admin")).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task RenamingTheOwner_ShowsInTheReceivedNote()
    {
        await using var factory = new NotesApiFactory();
        var (owner, anna, _, annaNoteId, shareId) = await Share(factory);
        var cursor = (await anna.Pull(0)).Cursor;
        Assert.Equal(HttpStatusCode.NoContent,
                     (await owner.PutJson("/api/Account/UserName",
                                          new
                                          {
                                              newUserName = "boss",
                                              password    = "admin"
                                          })).StatusCode);

        Assert.Equal((annaNoteId, "boss"), (Assert.Single((await anna.Pull(cursor)).Notes).Id, (await anna.GetNote(annaNoteId)).SharedBy!.UserName));

        // Also by an admin, and the owner sees the new names of people who accepted
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PatchJson($"/api/Admin/Users/{await GetUserId(factory, "anna")}", new { userName = "anne" })).StatusCode);
        Assert.Equal((shareId, "anne"), (Assert.Single((await owner.GetShares()).People).Id, (await owner.GetShares()).People[0].UserName));
    }
}