using System.Net;
using Notes.API.Models.Responses.Public;
using Notes.API.Models.Responses.Shares;
using Notes.API.Models.Responses.Shares.Sub;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     Sharing notes between the users of a test.
/// </summary>
public static class SharingExtensions
{
    extension(NotesApiFactory factory)
    {
        /// <summary>
        ///     Logs in the admin, who shares the notes, and creates and logs in the others. Their passwords are "&lt;name&gt;-password".
        /// </summary>
        public async Task<(HttpClient Owner, HttpClient[] Others)> LoginUsers(params string[] userNames)
        {
            var owner = factory.CreateApiClient();
            await owner.LoginAsAdmin();

            var others = new List<HttpClient>();
            foreach (var userName in userNames)
            {
                await owner.CreateUser(userName, $"{userName}-password");
                var client = factory.CreateApiClient();
                await client.Login(userName, $"{userName}-password");
                others.Add(client);
            }

            return (owner, others.ToArray());
        }
    }

    extension(HttpClient client)
    {
        public Task<HttpResponseMessage> InviteRaw(Guid noteId, string userName, bool canEdit = true, DateTime? expiresAt = null)
            => client.PostJson("/api/Shares/People",
                               new
                               {
                                   noteId,
                                   userName,
                                   canEdit,
                                   expiresAt
                               });

        public async Task<ShareData> Invite(Guid noteId, string userName, bool canEdit = true, DateTime? expiresAt = null)
        {
            var response = await client.InviteRaw(noteId, userName, canEdit, expiresAt);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<ShareData>();
        }

        public Task<HttpResponseMessage> UpdateShare(uint id, bool canEdit, DateTime? expiresAt = null)
            => client.PutJson($"/api/Shares/People/{id}",
                              new
                              {
                                  canEdit,
                                  expiresAt
                              });

        public async Task StopSharing(uint id)
            => Assert.Equal(HttpStatusCode.NoContent, (await client.Delete($"/api/Shares/People/{id}")).StatusCode);

        public Task<HttpResponseMessage> CreateLinkRaw
        (
            Guid      noteId,
            bool      isPublic  = false,
            bool      canEdit   = true,
            bool      singleUse = false,
            DateTime? expiresAt = null
        )
            => client.PostJson("/api/Shares/Links",
                               new
                               {
                                   noteId,
                                   isPublic,
                                   canEdit,
                                   singleUse,
                                   expiresAt
                               });

        public async Task<ShareLinkData> CreateLink
        (
            Guid      noteId,
            bool      isPublic  = false,
            bool      canEdit   = true,
            bool      singleUse = false,
            DateTime? expiresAt = null
        )
        {
            var response = await client.CreateLinkRaw(noteId, isPublic, canEdit, singleUse, expiresAt);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<ShareLinkData>();
        }

        public async Task RevokeLink(uint id)
            => Assert.Equal(HttpStatusCode.NoContent, (await client.Delete($"/api/Shares/Links/{id}")).StatusCode);

        public Task<HttpResponseMessage> GetLinkOfferRaw(string token)
            => client.PostJson("/api/Shares/Link", new { token });

        public async Task<ShareLinkOfferResponse> GetLinkOffer(string token)
        {
            var response = await client.GetLinkOfferRaw(token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<ShareLinkOfferResponse>();
        }

        public Task<HttpResponseMessage> AcceptLinkRaw(string token)
            => client.PostJson("/api/Shares/Link/Accept", new { token });

        /// <summary>
        ///     Accepts a link, and returns the id of the user's note.
        /// </summary>
        public async Task<Guid> AcceptLink(string token)
        {
            var response = await client.AcceptLinkRaw(token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.ReadJson<ShareAcceptResponse>()).NoteId;
        }

        public Task<HttpResponseMessage> OpenPublicLinkRaw(string token, bool useUp = false)
            => client.PostJson("/api/Public/Note",
                               new
                               {
                                   token,
                                   useUp
                               });

        public async Task<PublicNoteResponse> OpenPublicLink(string token, bool useUp = false)
        {
            var response = await client.OpenPublicLinkRaw(token, useUp);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.ReadJson<PublicNoteResponse>();
        }

        public Task<SharesResponse> GetShares()
            => client.GetJson<SharesResponse>("/api/Shares");

        /// <summary>
        ///     Accept, Decline or Ignore.
        /// </summary>
        public Task<HttpResponseMessage> AnswerInvitation(uint shareId, string answer)
            => client.PostJson($"/api/Shares/Invitations/{shareId}/{answer}");

        /// <summary>
        ///     Accepts the newest invitation, and returns the id of the new note.
        /// </summary>
        public async Task<Guid> AcceptInvitation()
        {
            var invitation = (await client.Pull(0)).Notices.First(n => n.Kind is NoticeKind.ShareInvited);
            var response   = await client.AnswerInvitation(invitation.ShareId!.Value, "Accept");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.ReadJson<ShareAcceptResponse>()).NoteId;
        }

        public Task<HttpResponseMessage> Adopt(Guid noteId)
            => client.PostJson($"/api/Shares/Received/{noteId}/Adopt");

        public async Task<NoteData> GetNote(Guid id)
            => (await client.Pull(0)).Notes.Single(n => n.Id == id);

        /// <summary>
        ///     The kinds of the user's notices, newest first.
        /// </summary>
        public async Task<NoticeKind[]> GetNoticeKinds()
            => (await client.Pull(0)).Notices.Select(n => n.Kind).ToArray();

        /// <summary>
        ///     Pushes a new title and text for a note, made from its current revision.
        /// </summary>
        public async Task<NoteSyncResultData> EditText(Guid id, string text, string? title = null)
        {
            var note = await client.GetNote(id);
            return Assert.Single((await client.Push(notes:
                                     [
                                         Changes.Note(id,
                                                      note.Revision,
                                                      title ?? note.Title,
                                                      text,
                                                      note.GroupId,
                                                      note.SortKey,
                                                      pinned: note.Pinned)
                                     ])).Notes);
        }
    }
}