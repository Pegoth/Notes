using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

/// <summary>
///     Links to notes, for users of the server and for anyone: the admin owns the notes.
/// </summary>
public class ShareLinkTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<Guid> AddNote(HttpClient client, string title = "Trip", string text = "Pack the bags")
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(SyncResultStatus.Applied, (await client.Push(notes: [Changes.Note(id, title: title, text: text, sortKey: "a0")])).Notes[0].Status);
        return id;
    }

    private static async Task AssertGone(HttpResponseMessage response)
        => await response.AssertError(HttpStatusCode.NotFound, ErrorCodes.ShareEnded);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Accept_TakesThePlaceOfAnInvitation(bool ignored)
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { ["Sharing:MaxPeoplePerNote"] = "1" });
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId = await AddNote(owner);
        var share  = await owner.Invite(noteId, "Anna");
        var link   = await owner.CreateLink(noteId, canEdit: false);
        if (ignored)
            Assert.Equal(HttpStatusCode.NoContent, (await others[0].AnswerInvitation(share.Id, "Ignore")).StatusCode);

        // She was invited to edit, so the link gives her that too
        Assert.True((await others[0].GetLinkOffer(link.Token)).CanEdit);
        await others[0].AcceptLink(link.Token);

        // The owner sees her once, and can't tell that the invitation never arrived
        var person = Assert.Single((await owner.GetShares()).People);
        Assert.Equal((share.Id, "anna", true, true), (person.Id, person.UserName, person.CanEdit, person.Accepted));
        Assert.Empty(await others[0].GetNoticeKinds());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_NeedsAnOwnNote(bool isPublic)
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId     = await AddNote(owner);
        var annaNoteId = await others[0].AcceptLink((await owner.CreateLink(noteId)).Token);

        await (await others[0].CreateLinkRaw(annaNoteId, isPublic)).AssertError(HttpStatusCode.Forbidden, ErrorCodes.Forbidden);
        await (await others[0].CreateLinkRaw(noteId, isPublic)).AssertError(HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await (await owner.CreateLinkRaw(noteId, isPublic, expiresAt: factory.Clock.GetUtcNow().UtcDateTime)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);

        // Nor can anybody else change or revoke one
        var link = await owner.CreateLink(noteId, isPublic);
        await AssertGone(await others[0].PutJson($"/api/Shares/Links/{link.Id}", new { canEdit = true }));
        await AssertGone(await others[0].Delete($"/api/Shares/Links/{link.Id}"));
        Assert.Empty((await others[0].GetShares()).Links);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task End_LeavesThoseWhoAccepted(bool delete)
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var noteId     = await AddNote(owner);
        var link       = await owner.CreateLink(noteId);
        var publicLink = await owner.CreateLink(noteId, true);
        var annaNoteId = await others[0].AcceptLink(link.Token);

        if (delete)
            Assert.Equal(SyncResultStatus.Applied, (await owner.Push(notes: [Changes.Note(noteId, (await owner.GetNote(noteId)).Revision, deleted: true)])).Notes[0].Status);
        else
        {
            await owner.RevokeLink(link.Id);
            await owner.RevokeLink(publicLink.Id);
            await AssertGone(await owner.Delete($"/api/Shares/Links/{link.Id}"));
            Assert.Equal(NoteSharing.People, (await owner.GetNote(noteId)).Sharing);
        }

        await AssertGone(await others[1].AcceptLinkRaw(link.Token));
        await AssertGone(await factory.CreateApiClient().OpenPublicLinkRaw(publicLink.Token));
        Assert.Empty((await owner.GetShares()).Links);

        // A revoked link stops nobody who came through it, a deleted note does
        Assert.Equal(delete, (await others[0].GetNote(annaNoteId)).SharedBy!.Ended);
    }

    [Fact]
    public async Task Accept_AddsTheNote_AndTheLinkStaysForOthers()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var noteId = await AddNote(owner);
        var link   = await owner.CreateLink(noteId, canEdit: false);
        Assert.Equal(NoteSharing.People, (await owner.GetNote(noteId)).Sharing);

        var offer = await others[0].GetLinkOffer(link.Token);
        Assert.Equal(("admin", "Trip", false, false, false, null), (offer.UserName, offer.NoteTitle, offer.CanEdit, offer.SingleUse, offer.IsOwn, offer.NoteId));

        var annaNoteId = await others[0].AcceptLink(link.Token);
        var note       = await others[0].GetNote(annaNoteId);
        Assert.Equal(("Trip", "Pack the bags", "admin", false, false), (note.Title, note.Text, note.SharedBy!.UserName, note.SharedBy.CanEdit, note.SharedBy.Ended));
        Assert.Equal(NoticeKind.ShareAccepted, Assert.Single(await owner.GetNoticeKinds()));

        // The second one may edit, because the owner changed the link. The first one keeps what the link said then
        Assert.Equal(HttpStatusCode.OK,
                     (await owner.PutJson($"/api/Shares/Links/{link.Id}",
                                          new
                                          {
                                              canEdit   = true,
                                              expiresAt = (DateTime?) null
                                          })).StatusCode);

        var bobNoteId = await others[1].AcceptLink(link.Token);
        await others[1].EditText(bobNoteId, "Pack the tent");
        Assert.Equal("Pack the tent", (await owner.GetNote(noteId)).Text);
        Assert.Equal("Pack the tent", (await others[0].GetNote(annaNoteId)).Text);
        Assert.Equal([("anna", false, true), ("bob", true, true)], (await owner.GetShares()).People.Select(p => (p.UserName, p.CanEdit, p.Accepted)));
    }

    [Fact]
    public async Task Accept_Again_GivesTheSameNote_AndDoesntUseUpTheLink()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId     = await AddNote(owner);
        var annaNoteId = await others[0].AcceptLink((await owner.CreateLink(noteId)).Token);

        var single = await owner.CreateLink(noteId, singleUse: true);
        Assert.Equal(annaNoteId, (await others[0].GetLinkOffer(single.Token)).NoteId);
        Assert.Equal(annaNoteId, await others[0].AcceptLink(single.Token));
        Assert.Contains((await owner.GetShares()).Links, l => l.Id == single.Id);
        Assert.Single((await others[0].Pull(0)).Notes);

        // The owner's own link leads to their note
        var own = await owner.GetLinkOffer(single.Token);
        Assert.Equal((true, noteId), (own.IsOwn, own.NoteId));
        await (await owner.AcceptLinkRaw(single.Token)).AssertError(HttpStatusCode.BadRequest, ErrorCodes.ShareWithSelf);
    }

    [Fact]
    public async Task Accept_ThatWorksOnce_IsUsedUpByTheFirst()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var link = await owner.CreateLink(await AddNote(owner), singleUse: true);

        // Looking doesn't use it up, and both at once don't both get it
        Assert.True((await others[0].GetLinkOffer(link.Token)).SingleUse);
        var responses = await Task.WhenAll(others.Select(o => o.AcceptLinkRaw(link.Token)));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.NotFound], responses.Select(r => r.StatusCode).Order());

        await AssertGone(await others[0].GetLinkOfferRaw(link.Token));
        Assert.Empty((await owner.GetShares()).Links);
        Assert.Single((await owner.GetShares()).People);
    }

    [Fact]
    public async Task Limits_CountPeopleAndLinks()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>
        {
            ["Sharing:MaxPeoplePerNote"] = "1",
            ["Sharing:MaxLinksPerNote"]  = "2"
        });

        var (owner, others) = await factory.LoginUsers("anna", "bob");
        var noteId = await AddNote(owner);
        var link   = await owner.CreateLink(noteId, singleUse: true);
        await owner.CreateLink(noteId, true, expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddHours(1));
        await (await owner.CreateLinkRaw(noteId)).AssertError(HttpStatusCode.Conflict, ErrorCodes.TooManyLinks);

        // One whose time is over makes room
        await owner.Invite(noteId, "nobody", expiresAt: factory.Clock.GetUtcNow().UtcDateTime.AddHours(1));
        await (await others[0].AcceptLinkRaw(link.Token)).AssertError(HttpStatusCode.Conflict, ErrorCodes.TooManyShares);
        factory.Clock.Advance(TimeSpan.FromHours(1));
        await owner.CreateLink(noteId);

        // A refused one isn't used up
        await others[0].AcceptLink(link.Token);
        await (await others[1].AcceptLinkRaw((await owner.GetShares()).Links[0].Token)).AssertError(HttpStatusCode.Conflict, ErrorCodes.TooManyShares);
    }

    [Fact]
    public async Task LogItOut_EndsTheLinksOfTheDevice_AndWhoCameThroughThem()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId = await AddNote(owner);
        var own    = await owner.CreateLink(noteId, true);

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var stranger = factory.CreateApiClient();
        await stranger.LoginAsAdmin();
        var stolen     = await stranger.CreateLink(noteId, true);
        var annaNoteId = await others[0].AcceptLink((await stranger.CreateLink(noteId)).Token);

        var notice = (await owner.Pull(0)).Notices.Single(n => n.Kind is NoticeKind.NewLogin);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostJson($"/api/Account/Notices/{notice.Id}/LogOut")).StatusCode);

        await AssertGone(await factory.CreateApiClient().OpenPublicLinkRaw(stolen.Token));
        Assert.True((await others[0].GetNote(annaNoteId)).SharedBy!.Ended);
        Assert.Equal(own.Id, Assert.Single((await owner.GetShares()).Links).Id);
    }

    [Fact]
    public async Task Public_ShowsOnlyTheTitleAndTheContent()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await factory.LoginUsers();
        var groupId = Guid.CreateVersion7();
        var noteId  = Guid.CreateVersion7();
        await owner.Push([Changes.Group(groupId, "Private group")],
        [
            Changes.Checklist(noteId,
                              [Changes.Item(Guid.CreateVersion7(), "Tent", true, true, Changes.Item(Guid.CreateVersion7(), "Pegs"))],
                              title: "Trip",
                              groupId: groupId)
        ]);

        var link = await owner.CreateLink(noteId, true);
        Assert.Equal((true, false), (link.IsPublic, link.CanEdit));
        Assert.Equal(NoteSharing.Public, (await owner.GetNote(noteId)).Sharing);

        var response = await factory.CreateApiClient().OpenPublicLinkRaw(link.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);

        // Every property, so a new one doesn't get in unseen
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("""{"singleUse":false,"note":{"type":"Checklist","title":"Trip","text":null,"items":[{"text":"Tent","checked":true,"children":[{"text":"Pegs","checked":false,"children":[]}]}]}}""",
                     JsonSerializer.Serialize(json));
    }

    [Fact]
    public async Task Public_ShowsTheNoteAsItIsNow_AndCounts()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId  = await AddNote(owner);
        var link    = await owner.CreateLink(noteId, true);
        var cursor  = (await owner.Pull(0)).Cursor;
        var visitor = factory.CreateApiClient();

        Assert.Equal("Pack the bags", (await visitor.OpenPublicLink(link.Token)).Note!.Text);
        Assert.Equal(cursor, (await owner.Pull(0)).Cursor);
        await owner.EditText(noteId, "Pack the tent");
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal("Pack the tent", (await visitor.OpenPublicLink(link.Token)).Note!.Text);

        var opened = Assert.Single((await owner.GetShares()).Links);
        Assert.Equal((2, factory.Clock.GetUtcNow().UtcDateTime), (opened.OpenCount, opened.LastOpenedAt!.Value));

        // Neither kind works as the other
        await AssertGone(await others[0].GetLinkOfferRaw(link.Token));
        await AssertGone(await others[0].AcceptLinkRaw(link.Token));
        await AssertGone(await visitor.OpenPublicLinkRaw((await owner.CreateLink(noteId)).Token));
        await AssertGone(await visitor.OpenPublicLinkRaw("nonsense"));
        await (await visitor.GetLinkOfferRaw(link.Token)).AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Public_ThatWorksOnce_AsksFirst_AndTellsTheOwner()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await factory.LoginUsers();
        var noteId   = await AddNote(owner);
        var link     = await owner.CreateLink(noteId, true, singleUse: true);
        var visitors = new[] { factory.CreateApiClient(), factory.CreateApiClient() };

        // The preview of a chat app only gets this
        var question = await visitors[0].OpenPublicLink(link.Token);
        Assert.Equal((true, null), (question.SingleUse, question.Note));

        var responses = await Task.WhenAll(visitors.Select(v => v.OpenPublicLinkRaw(link.Token, true)));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.NotFound], responses.Select(r => r.StatusCode).Order());
        await AssertGone(await visitors[0].OpenPublicLinkRaw(link.Token));

        Assert.Empty((await owner.GetShares()).Links);
        Assert.Null((await owner.GetNote(noteId)).Sharing);
        var notice = Assert.Single((await owner.Pull(0)).Notices);
        Assert.Equal((NoticeKind.LinkOpened, "Trip", noteId, null), (notice.Kind, notice.NoteTitle, notice.NoteId, notice.UserName));
    }

    [Fact]
    public async Task NoticeIds_DontTellWhetherAnInvitationArrived()
    {
        await using var factory = new NotesApiFactory();
        var (owner, _) = await factory.LoginUsers("anna");
        var noteId  = await AddNote(owner);
        var visitor = factory.CreateApiClient();

        // The owner can make notices of their own at will, right before and after an invitation
        foreach (var name in new[] { null, "anna", "nobody" })
        {
            if (name is not null)
                await owner.Invite(noteId, name);

            var link = await owner.CreateLink(noteId, true, singleUse: true);
            await visitor.OpenPublicLink(link.Token, true);
        }

        var ids = (await owner.Pull(0)).Notices.Select(n => (long) n.Id).Order().ToArray();
        Assert.Equal(3, ids.Length);
        Assert.All(ids.Zip(ids.Skip(1), (a, b) => b - a), gap => Assert.True(gap > 10));
    }

    [Fact]
    public async Task Public_TurnedOff_StopsThem_UntilTheVariableIsGone()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            string token;
            Guid   noteId;
            await using (var factory = new NotesApiFactory(directory: directory))
            {
                var (owner, _) = await factory.LoginUsers();
                noteId         = await AddNote(owner);
                token          = (await owner.CreateLink(noteId, true)).Token;
                Assert.True((await owner.GetShares()).PublicLinks);
            }

            await using (var factory = new NotesApiFactory(directory: directory, settings: new Dictionary<string, string> { ["DISABLE_PUBLIC_SHARING"] = "true" }))
            {
                var owner = factory.CreateApiClient();
                await owner.LoginAsAdmin();
                await AssertGone(await factory.CreateApiClient().OpenPublicLinkRaw(token));
                await (await owner.CreateLinkRaw(noteId, true)).AssertError(HttpStatusCode.Forbidden, ErrorCodes.PublicSharingDisabled);

                // It can still be seen and revoked, and links for users go on working
                var shares = await owner.GetShares();
                Assert.False(shares.PublicLinks);
                Assert.Single(shares.Links);
                await owner.CreateLink(noteId);
            }

            await using (var factory = new NotesApiFactory(directory: directory))
            {
                Assert.Equal("Trip", (await factory.CreateApiClient().OpenPublicLink(token)).Note!.Title);
            }
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task Time_EndsOnlyLinksThatHaveOne()
    {
        await using var factory = new NotesApiFactory();
        var (owner, others) = await factory.LoginUsers("anna");
        var noteId  = await AddNote(owner);
        var end     = factory.Clock.GetUtcNow().UtcDateTime.AddHours(1);
        var ending  = await owner.CreateLink(noteId, expiresAt: end);
        var ending2 = await owner.CreateLink(noteId, true, expiresAt: end);
        var lasting = await owner.CreateLink(noteId, true);
        Assert.Equal(end, (await others[0].GetLinkOffer(ending.Token)).ExpiresAt);

        factory.Clock.Advance(TimeSpan.FromHours(1));
        await AssertGone(await others[0].AcceptLinkRaw(ending.Token));
        await AssertGone(await factory.CreateApiClient().OpenPublicLinkRaw(ending2.Token));
        await AssertGone(await owner.PutJson($"/api/Shares/Links/{ending.Id}", new { canEdit = true }));
        Assert.Equal(lasting.Id, Assert.Single((await owner.GetShares()).Links).Id);

        for (var i = 0; i < 14; i++)
        {
            factory.Clock.Advance(TimeSpan.FromDays(28));
            await owner.Pull(0);
        }

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(lasting.Id, Assert.Single(db.ShareLinks.ToList()).Id);
        }

        Assert.Equal("Trip", (await factory.CreateApiClient().OpenPublicLink(lasting.Token)).Note!.Title);
    }
}