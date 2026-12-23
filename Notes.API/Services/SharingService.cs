using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Requests.Shares;
using Notes.API.Models.Responses.Public;
using Notes.API.Models.Responses.Public.Sub;
using Notes.API.Models.Responses.Shares;
using Notes.API.Models.Responses.Shares.Sub;
using Notes.API.Models.Responses.Sync.Sub;
using Notes.API.Models.Sync;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     Sharing notes: invitations and their answers, links, the rights, and ending it. What it does to the notes is up to <see cref="LinkedNotesService" />.
///     An owner must not find out who has an account here. So an invitation to a name that nobody has, or to someone who ignores the owner, is stored and shown like any
///     other, and just never arrives.
/// </summary>
public class SharingService
(
    NotesDbContext          db,
    LinkedNotesService      linkedNotes,
    VersionRecorder         versions,
    ISyncNotifier           notifier,
    TimeProvider            time,
    SharingConfig           config,
    ILogger<SharingService> logger
)
{
    public const int DefaultMaxPeoplePerNote = 20;

    public const int DefaultMaxLinksPerNote = 20;

    // As long as a session's token, so nobody can guess one
    private const int LinkTokenBytes = 32;

    /// <summary>
    ///     Everything that the user shares, and whom they ignore. Invitations whose time is over are left out.
    /// </summary>
    public async Task<SharesResponse> Get(uint userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        return new()
        {
            People = await db.Shares
                             .Where(s => s.OwnerId == userId && s.NoteId != null && (s.ExpiresAt == null || s.ExpiresAt > now))
                             .OrderBy(s => s.Id)
                             .Select(s => new ShareData
                              {
                                  Id     = s.Id,
                                  NoteId = s.NoteId!.Value,
                                  UserName = s.State == ShareState.Accepted
                                                 ? s.Recipient!.UserName
                                                 : s.RecipientName,
                                  CanEdit    = s.CanEdit,
                                  Accepted   = s.State == ShareState.Accepted,
                                  CreatedAt  = s.CreatedAt,
                                  ExpiresAt  = s.ExpiresAt,
                                  AcceptedAt = s.AcceptedAt
                              })
                             .ToArrayAsync(cancellationToken),
            Links = (await db.ShareLinks
                             .Where(l => l.Note!.UserId == userId && (l.ExpiresAt == null || l.ExpiresAt > now))
                             .OrderBy(l => l.Id)
                             .ToArrayAsync(cancellationToken)).Select(ToData)
                                                              .ToArray(),
            PublicLinks = config.PublicEnabled,
            Ignored = await db.IgnoredUsers
                              .Where(i => i.UserId == userId)
                              .OrderBy(i => i.IgnoredUser!.NormalizedUserName)
                              .Select(i => new IgnoredUserData
                               {
                                   Id        = i.Id,
                                   UserName  = i.IgnoredUser!.UserName,
                                   CreatedAt = i.CreatedAt
                               })
                              .ToArrayAsync(cancellationToken)
        };
    }

    #region Owner
    /// <summary>
    ///     Invites someone to a note.
    /// </summary>
    /// <returns>The invitation, or the error. The only errors are those that say nothing about the other user.</returns>
    public Task<(ShareData? Share, string? ErrorCode)> Invite(uint userId, uint sessionId, ShareCreateRequest request, CancellationToken cancellationToken)
        => Change<ShareData>(userId,
                             sessionId,
                             "invite",
                             async push =>
                             {
                                 var note = await GetNote(push, request.NoteId, cancellationToken);
                                 if (note is null)
                                     return (null, ErrorCodes.NotFound);

                                 // Only the owner decides who gets it
                                 if (note.ReceivedShare is not null)
                                     return (null, ErrorCodes.Forbidden);

                                 var userName       = request.UserName.Trim();
                                 var normalizedName = UserDbo.Normalize(userName);
                                 if (normalizedName == push.User.NormalizedUserName)
                                     return (null, ErrorCodes.ShareWithSelf);

                                 // Before counting, so what is over makes room
                                 foreach (var over in note.Shares.Where(s => s.ExpiresAt <= push.Now).ToList())
                                     linkedNotes.End(push, note, over, ShareEndReason.Stopped);

                                 if (note.Shares.Any(s => GetNormalizedName(push, s) == normalizedName))
                                     return (null, ErrorCodes.AlreadyShared);

                                 if (note.Shares.Count >= (config.MaxPeoplePerNote ?? DefaultMaxPeoplePerNote))
                                     return (null, ErrorCodes.TooManyShares);

                                 // Someone who was renamed can have the note already, under a name that the owner doesn't know. That mustn't show either
                                 var recipient = await db.Users
                                                         .Where(u => u.NormalizedUserName == normalizedName && !db.IgnoredUsers.Any(i => i.UserId == u.Id && i.IgnoredUserId == push.UserId))
                                                         .Select(u => (uint?) u.Id)
                                                         .FirstOrDefaultAsync(cancellationToken);

                                 if (note.Shares.Any(s => s.RecipientId == recipient))
                                     recipient = null;

                                 var share = new ShareDbo
                                 {
                                     OwnerId       = push.UserId,
                                     OwnerName     = push.User.UserName,
                                     RecipientId   = recipient,
                                     RecipientName = userName,
                                     CanEdit       = request.CanEdit,
                                     State         = ShareState.Waiting,
                                     DeviceTime    = push.Session!.DeviceTime,
                                     CreatedAt     = push.Now,
                                     ExpiresAt     = request.ExpiresAt?.ToUniversalTime()
                                 };

                                 note.Shares.Add(share);
                                 note.Revision = push.GetRevision();

                                 if (recipient is {} recipientId)
                                 {
                                     await linkedNotes.LoadUsers(push, [recipientId], cancellationToken);
                                     linkedNotes.AddNotice(push.Others[recipientId],
                                                           NoticeKind.ShareInvited,
                                                           push.User.UserName,
                                                           note.Title,
                                                           share: share);
                                 }

                                 // For its id
                                 await db.SaveChangesAsync(cancellationToken);
                                 return (ToData(push, share), null);
                             },
                             cancellationToken);

    /// <summary>
    ///     Changes what someone may do with a note, and until when they can accept it.
    /// </summary>
    public Task<(ShareData? Share, string? ErrorCode)> Update(uint userId, uint sessionId, uint shareId, ShareUpdateRequest request, CancellationToken cancellationToken)
        => Change<ShareData>(userId,
                             sessionId,
                             "update",
                             async push =>
                             {
                                 if (await GetShare(push, shareId, cancellationToken) is not var (_, share))
                                     return (null, ErrorCodes.ShareEnded);

                                 share.CanEdit = request.CanEdit;
                                 if (share.State is ShareState.Accepted)
                                 {
                                     // The note's sharing state changes, so the recipient's devices must load it
                                     share.RecipientNote!.Revision = push.Others[share.RecipientNote.UserId].GetRevision();
                                     return (ToData(push, share), null);
                                 }

                                 share.ExpiresAt = request.ExpiresAt?.ToUniversalTime();
                                 if (share.RecipientId is {} recipientId)
                                     push.Others[recipientId].GetRevision();

                                 return (ToData(push, share), null);
                             },
                             cancellationToken);

    /// <summary>
    ///     Stops sharing a note with someone, or withdraws the invitation.
    /// </summary>
    /// <returns>The error, or null.</returns>
    public async Task<string?> Stop(uint userId, uint sessionId, uint shareId, CancellationToken cancellationToken)
        => (await Change<object>(userId,
                                 sessionId,
                                 "stop",
                                 async push =>
                                 {
                                     if (await GetShare(push, shareId, cancellationToken) is not var (note, share))
                                         return (null, ErrorCodes.ShareEnded);

                                     linkedNotes.End(push, note, share, ShareEndReason.Stopped);
                                     note.Revision = push.GetRevision();
                                     return default;
                                 },
                                 cancellationToken)).ErrorCode;

    /// <summary>
    ///     Makes a link to a note.
    /// </summary>
    public Task<(ShareLinkData? Link, string? ErrorCode)> CreateLink(uint userId, uint sessionId, ShareLinkCreateRequest request, CancellationToken cancellationToken)
        => Change<ShareLinkData>(userId,
                                 sessionId,
                                 "create-link",
                                 async push =>
                                 {
                                     if (request.IsPublic && !config.PublicEnabled)
                                         return (null, ErrorCodes.PublicSharingDisabled);

                                     var note = await GetNote(push, request.NoteId, cancellationToken);
                                     if (note is null)
                                         return (null, ErrorCodes.NotFound);

                                     if (note.ReceivedShare is not null)
                                         return (null, ErrorCodes.Forbidden);

                                     foreach (var over in note.ShareLinks.Where(l => l.ExpiresAt <= push.Now).ToList())
                                         note.ShareLinks.Remove(over);

                                     if (note.ShareLinks.Count >= (config.MaxLinksPerNote ?? DefaultMaxLinksPerNote))
                                         return (null, ErrorCodes.TooManyLinks);

                                     var link = new ShareLinkDbo
                                     {
                                         Token      = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(LinkTokenBytes)),
                                         IsPublic   = request.IsPublic,
                                         CanEdit    = request.CanEdit && !request.IsPublic,
                                         SingleUse  = request.SingleUse,
                                         DeviceTime = push.Session!.DeviceTime,
                                         CreatedAt  = push.Now,
                                         ExpiresAt  = request.ExpiresAt?.ToUniversalTime()
                                     };

                                     note.ShareLinks.Add(link);
                                     note.Revision = push.GetRevision();

                                     // For its id
                                     await db.SaveChangesAsync(cancellationToken);
                                     return (ToData(link), null);
                                 },
                                 cancellationToken);

    /// <summary>
    ///     Changes what a link lets people do, and until when it works.
    /// </summary>
    public Task<(ShareLinkData? Link, string? ErrorCode)> UpdateLink(uint userId, uint sessionId, uint linkId, ShareUpdateRequest request, CancellationToken cancellationToken)
        => Change<ShareLinkData>(userId,
                                 sessionId,
                                 "update-link",
                                 async push =>
                                 {
                                     if (await GetOwnLink(push, linkId, cancellationToken) is not {} link)
                                         return (null, ErrorCodes.ShareEnded);

                                     link.CanEdit   = request.CanEdit && !link.IsPublic;
                                     link.ExpiresAt = request.ExpiresAt?.ToUniversalTime();
                                     return (ToData(link), null);
                                 },
                                 cancellationToken);

    /// <summary>
    ///     Revokes a link. Nobody who accepted it loses the note.
    /// </summary>
    /// <returns>The error, or null.</returns>
    public async Task<string?> RevokeLink(uint userId, uint sessionId, uint linkId, CancellationToken cancellationToken)
        => (await Change<object>(userId,
                                 sessionId,
                                 "revoke-link",
                                 async push =>
                                 {
                                     if (await GetOwnLink(push, linkId, cancellationToken) is not {} link)
                                         return (null, ErrorCodes.ShareEnded);

                                     link.Note!.Revision = push.GetRevision();
                                     db.ShareLinks.Remove(link);
                                     return default;
                                 },
                                 cancellationToken)).ErrorCode;

    /// <summary>
    ///     Ends everything that one of the user's devices shared, after it was logged out as a stranger's.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="deviceTime">What stands for the device (<see cref="SessionDbo.GetDeviceTime" />).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task EndSharedByDevice(uint userId, DateTime deviceTime, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
            return;

        var push = new PushState(user, time.GetUtcNow().UtcDateTime, null);
        var notes = await db.Notes
                            .AsTracking()
                            .IncludeSharing()
                            .Where(n => n.UserId == userId && (n.Shares.Any(s => s.DeviceTime == deviceTime) || n.ShareLinks.Any(l => l.DeviceTime == deviceTime)))
                            .ToListAsync(cancellationToken);

        await linkedNotes.Load(push, notes, cancellationToken);
        foreach (var note in notes)
        {
            foreach (var share in note.Shares.Where(s => s.DeviceTime == deviceTime).ToList())
                linkedNotes.End(push, note, share, ShareEndReason.Stopped);

            foreach (var link in note.ShareLinks.Where(l => l.DeviceTime == deviceTime).ToList())
                note.ShareLinks.Remove(link);

            note.Revision = push.GetRevision();
        }

        await Commit(push, () => transaction.CommitAsync(cancellationToken), cancellationToken);
        if (notes.Count > 0)
            logger.LogInformation("Ended the sharing of {Count} notes of user {UserId} that a logged out device had started.", notes.Count, userId);
    }
    #endregion

    #region Recipient
    /// <summary>
    ///     Accepts an invitation: the user gets a note of their own, on top and without a group.
    /// </summary>
    public Task<(ShareAcceptResponse? Response, string? ErrorCode)> Accept(uint userId, uint sessionId, uint shareId, CancellationToken cancellationToken)
        => Change<ShareAcceptResponse>(userId,
                                       sessionId,
                                       "accept",
                                       async push =>
                                       {
                                           if (await GetInvitation(push, shareId, cancellationToken) is not {} share)
                                               return (null, ErrorCodes.ShareEnded);

                                           return (await Accept(push, share.Note!, share, cancellationToken), null);
                                       },
                                       cancellationToken);

    /// <summary>
    ///     What a link offers the user, or null when it doesn't work.
    /// </summary>
    public async Task<ShareLinkOfferResponse?> GetLinkOffer(uint userId, string token, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        if (await FindLink(token, false, now, cancellationToken) is not {} link)
            return null;

        var note = await db.Notes
                           .Include(n => n.User)
                           .Include(n => n.Shares)
                           .FirstOrDefaultAsync(n => n.Id == link.NoteId, cancellationToken);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (note is null || user is null)
            return null;

        var isOwn = note.UserId == userId;
        return new()
        {
            UserName  = note.User!.UserName,
            NoteTitle = note.Title,
            CanEdit   = link.CanEdit || GetInvitations(note, user).Any(s => s.CanEdit && !IsOver(s, now)),
            SingleUse = link.SingleUse,
            ExpiresAt = link.ExpiresAt,
            IsOwn     = isOwn,
            NoteId = isOwn
                         ? note.Id
                         : note.Shares.FirstOrDefault(s => s.State is ShareState.Accepted && s.RecipientId == userId)?.RecipientNoteId
        };
    }

    /// <summary>
    ///     Accepts the note of a link like an invitation. It takes the place of an open one to the same person, which also gives them its right.
    /// </summary>
    public Task<(ShareAcceptResponse? Response, string? ErrorCode)> AcceptLink(uint userId, uint sessionId, string token, CancellationToken cancellationToken)
        => Change<ShareAcceptResponse>(userId,
                                       sessionId,
                                       "accept-link",
                                       async push =>
                                       {
                                           if (await FindLink(token, false, push.Now, cancellationToken) is not {} found)
                                               return (null, ErrorCodes.ShareEnded);

                                           var origin = await db.Notes
                                                                .AsTracking()
                                                                .Include(n => n.Entries)
                                                                .IncludeSharing()
                                                                .FirstAsync(n => n.Id == found.NoteId, cancellationToken);

                                           if (origin.UserId == push.UserId)
                                               return (null, ErrorCodes.ShareWithSelf);

                                           if (origin.Shares.FirstOrDefault(s => s.State is ShareState.Accepted && s.RecipientId == push.UserId) is { RecipientNoteId: {} noteId })
                                               return (new() { NoteId = noteId }, null);

                                           await linkedNotes.LoadUsers(push, [origin.UserId], cancellationToken);

                                           var link        = origin.ShareLinks.Single(l => l.Id == found.Id);
                                           var invitations = GetInvitations(origin, push.User);
                                           var share       = invitations.FirstOrDefault();
                                           var canEdit     = link.CanEdit || invitations.Any(s => s.CanEdit && !IsOver(s, push.Now));
                                           foreach (var other in invitations.Skip(1))
                                           {
                                               origin.Shares.Remove(other);
                                               db.Shares.Remove(other);
                                           }

                                           if (share is null)
                                           {
                                               if (origin.Shares.Count(s => !IsOver(s, push.Now)) >= (config.MaxPeoplePerNote ?? DefaultMaxPeoplePerNote))
                                                   return (null, ErrorCodes.TooManyShares);

                                               var owner = push.Others[origin.UserId].User;
                                               share = new()
                                               {
                                                   OwnerId       = owner.Id,
                                                   OwnerName     = owner.UserName,
                                                   RecipientName = push.User.UserName,

                                                   // Logging out the device that made the link ends this too
                                                   DeviceTime = link.DeviceTime,
                                                   CreatedAt  = push.Now
                                               };

                                               origin.Shares.Add(share);
                                           }

                                           share.RecipientId = push.UserId;
                                           share.CanEdit     = canEdit;
                                           if (link.SingleUse)
                                               origin.ShareLinks.Remove(link);

                                           return (await Accept(push, origin, share, cancellationToken), null);
                                       },
                                       cancellationToken);

    /// <summary>
    ///     Declines an invitation, which the owner is told.
    /// </summary>
    /// <returns>The error, or null.</returns>
    public async Task<string?> Decline(uint userId, uint sessionId, uint shareId, CancellationToken cancellationToken)
        => (await Change<object>(userId,
                                 sessionId,
                                 "decline",
                                 async push =>
                                 {
                                     if (await GetInvitation(push, shareId, cancellationToken) is not {} share)
                                         return (null, ErrorCodes.ShareEnded);

                                     // The name as the owner typed it: the user may have another one by now
                                     var origin = share.Note!;
                                     var owner  = push.Others[origin.UserId];
                                     origin.Revision = owner.GetRevision();
                                     linkedNotes.AddNotice(owner,
                                                           NoticeKind.ShareDeclined,
                                                           share.RecipientName,
                                                           origin.Title,
                                                           origin.Id);

                                     // Its notice goes with it
                                     db.Shares.Remove(share);
                                     push.GetRevision();
                                     return default;
                                 },
                                 cancellationToken)).ErrorCode;

    /// <summary>
    ///     Ignores who sent an invitation: it and their other ones never arrived, as far as the owner can tell, and no more will.
    /// </summary>
    /// <returns>The error, or null.</returns>
    public async Task<string?> Ignore(uint userId, uint sessionId, uint shareId, CancellationToken cancellationToken)
        => (await Change<object>(userId,
                                 sessionId,
                                 "ignore",
                                 async push =>
                                 {
                                     if (await GetInvitation(push, shareId, cancellationToken) is not {} share)
                                         return (null, ErrorCodes.ShareEnded);

                                     var ownerId = share.OwnerId;
                                     var shares = await db.Shares
                                                          .AsTracking()
                                                          .Where(s => s.OwnerId == ownerId && s.RecipientId == push.UserId && s.State == ShareState.Waiting)
                                                          .ToListAsync(cancellationToken);

                                     foreach (var ignored in shares)
                                         ignored.RecipientId = null;

                                     await DeleteNotices(push, shares.Select(s => s.Id).ToList(), cancellationToken);
                                     db.IgnoredUsers.Add(new()
                                     {
                                         UserId        = push.UserId,
                                         IgnoredUserId = ownerId!.Value,
                                         CreatedAt     = push.Now
                                     });

                                     push.GetRevision();
                                     return default;
                                 },
                                 cancellationToken)).ErrorCode;

    /// <summary>
    ///     Gets invitations from someone again. Earlier ones don't come back.
    /// </summary>
    /// <returns>False when the user doesn't ignore them.</returns>
    public async Task<bool> StopIgnoring(uint userId, uint id, CancellationToken cancellationToken)
        => await db.IgnoredUsers.Where(i => i.Id == id && i.UserId == userId).ExecuteDeleteAsync(cancellationToken) > 0;

    /// <summary>
    ///     Makes a note that is no longer shared the user's own.
    /// </summary>
    /// <returns>The error, or null, also when it is their own already.</returns>
    public async Task<string?> Adopt(uint userId, uint sessionId, Guid noteId, CancellationToken cancellationToken)
        => (await Change<object>(userId,
                                 sessionId,
                                 "adopt",
                                 async push =>
                                 {
                                     var note = await GetNote(push, noteId, cancellationToken);
                                     if (note is null)
                                         return (null, ErrorCodes.NotFound);

                                     if (note.ReceivedShare is not {} share)
                                         return default;

                                     if (share.State is not ShareState.Ended)
                                         return (null, ErrorCodes.Forbidden);

                                     linkedNotes.Leave(push, note);
                                     note.Revision = push.GetRevision();
                                     return default;
                                 },
                                 cancellationToken)).ErrorCode;
    #endregion

    #region Public
    /// <summary>
    ///     The note of a public link, for anyone.
    /// </summary>
    /// <param name="token">The secret part of the link.</param>
    /// <param name="useUp">Whether to use up a link that works only once. Otherwise the answer only says that it is one, so the preview of a chat app doesn't use it up.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Null when the link doesn't work.</returns>
    public async Task<PublicNoteResponse?> OpenPublicLink(string token, bool useUp, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("sharing.open");

        var now = time.GetUtcNow().UtcDateTime;
        if (!config.PublicEnabled || await FindLink(token, true, now, cancellationToken) is not {} link)
            return null;

        if (link.SingleUse)
            return useUp
                       ? await UseUp(token, cancellationToken)
                       : new() { SingleUse = true };

        // One query, so the entries belong to the same state as the rest
        var note = await db.Notes
                           .AsSingleQuery()
                           .Include(n => n.Entries)
                           .FirstOrDefaultAsync(n => n.Id == link.NoteId && n.DeletedAt == null, cancellationToken);

        if (note is null)
            return null;

        await db.ShareLinks
                .Where(l => l.Id == link.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.OpenCount, l => l.OpenCount + 1).SetProperty(l => l.LastOpenedAt, now), cancellationToken);

        return new()
        {
            SingleUse = false,
            Note      = ToPublicData(note)
        };
    }

    /// <summary>
    ///     Opens a link that works only once. The immediate transaction makes a second visitor wait, who then finds it gone.
    /// </summary>
    private async Task<PublicNoteResponse?> UseUp(string token, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var now = time.GetUtcNow().UtcDateTime;
        if (await FindLink(token, true, now, cancellationToken) is not {} link)
            return null;

        var note = await db.Notes
                           .AsTracking()
                           .Include(n => n.Entries)
                           .Include(n => n.User)
                           .Include(n => n.ShareLinks)
                           .FirstAsync(n => n.Id == link.NoteId, cancellationToken);

        var push = new PushState(note.User!, now, null);
        note.ShareLinks.Remove(note.ShareLinks.Single(l => l.Id == link.Id));
        note.Revision = push.GetRevision();
        linkedNotes.AddNotice(push,
                              NoticeKind.LinkOpened,
                              null,
                              note.Title,
                              note.Id);

        await Commit(push, () => transaction.CommitAsync(cancellationToken), cancellationToken);
        return new()
        {
            SingleUse = true,
            Note      = ToPublicData(note)
        };
    }
    #endregion

    #region Users
    /// <summary>
    ///     Ends the sharings of a user who is about to be deleted, on both sides. Runs in the caller's transaction and saves.
    /// </summary>
    /// <returns>What to pass to <see cref="LinkedNotesService.NotifyOthers" /> after the commit.</returns>
    public async Task<PushState> RemoveUser(UserDbo user, CancellationToken cancellationToken)
    {
        var push = new PushState(user, time.GetUtcNow().UtcDateTime, null);
        var notes = await db.Notes
                            .AsTracking()
                            .IncludeSharing()
                            .Where(n => n.UserId == user.Id && (n.ReceivedShare != null || n.Shares.Any()))
                            .ToListAsync(cancellationToken);

        await linkedNotes.Load(push, notes, cancellationToken);
        foreach (var note in notes)
            linkedNotes.EndAll(push, note, ShareEndReason.AccountDeleted);

        await db.SaveChangesAsync(cancellationToken);
        return push;
    }

    /// <summary>
    ///     Shows the new name of a user in the notes that others received from them. Runs in the caller's transaction, after the user was saved, and saves.
    /// </summary>
    /// <returns>What to pass to <see cref="LinkedNotesService.NotifyOthers" /> after the commit.</returns>
    public async Task<PushState> RenameUser(UserDbo user, CancellationToken cancellationToken)
    {
        var push = new PushState(user, time.GetUtcNow().UtcDateTime, null);
        var shares = await db.Shares
                             .AsTracking()
                             .Include(s => s.RecipientNote)
                             .Where(s => s.OwnerId == user.Id && s.RecipientNoteId != null)
                             .ToListAsync(cancellationToken);

        await linkedNotes.LoadUsers(push, shares.Select(s => s.RecipientNote!.UserId), cancellationToken);
        foreach (var share in shares)
        {
            share.OwnerName               = user.UserName;
            share.RecipientNote!.Revision = push.Others[share.RecipientNote.UserId].GetRevision();
        }

        await db.SaveChangesAsync(cancellationToken);
        return push;
    }
    #endregion

    #region Helpers
    /// <summary>
    ///     Runs a change in an immediate transaction, so two answers to the same invitation or a change of the note can't happen in between. An error changes nothing.
    /// </summary>
    private async Task<(T? Value, string? ErrorCode)> Change<T>
    (
        uint                                                 userId,
        uint                                                 sessionId,
        string                                               name,
        Func<PushState, Task<(T? Value, string? ErrorCode)>> change,
        CancellationToken                                    cancellationToken
    ) where T : class
    {
        using var activity = Telemetry.StartActivity($"sharing.{name}");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Read inside the transaction: logging out a stranger's device also ends what it shared, so it may not share anything right after that
        var user    = await db.Users.AsTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        var session = await db.GetPushSession(userId, sessionId, cancellationToken);
        if (user is null || session is null)
            return (null, ErrorCodes.Unauthorized);

        var push   = new PushState(user, time.GetUtcNow().UtcDateTime, session);
        var result = await change(push);

        activity?.SetTag("user.id", userId);
        activity?.SetTag("error", result.ErrorCode);
        if (result.ErrorCode is not null)
            return result;

        await Commit(push, () => transaction.CommitAsync(cancellationToken), cancellationToken);
        logger.LogInformation("User {UserId} changed a sharing: {Change}.", userId, name);

        return result;
    }

    private async Task Commit(PushState push, Func<Task> commit, CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        await commit();

        if (push.NewRevision is not null)
            notifier.Notify(push.UserId);

        linkedNotes.NotifyOthers(push);
    }

    /// <summary>
    ///     A live note of the user with its sharings, tracked, and with everything that is linked to it.
    /// </summary>
    private async Task<NoteDbo?> GetNote(PushState push, Guid noteId, CancellationToken cancellationToken)
    {
        var note = await db.Notes
                           .AsTracking()
                           .Include(n => n.Entries)
                           .IncludeSharing()
                           .FirstOrDefaultAsync(n => n.Id == noteId && n.UserId == push.UserId && n.DeletedAt == null, cancellationToken);

        if (note is not null)
            await linkedNotes.Load(push, [note], cancellationToken);

        return note;
    }

    /// <summary>
    ///     One of the user's own sharings with its note, or null when it ended meanwhile.
    /// </summary>
    private async Task<(NoteDbo Note, ShareDbo Share)?> GetShare(PushState push, uint shareId, CancellationToken cancellationToken)
    {
        var noteId = await db.Shares
                             .Where(s => s.Id == shareId && s.OwnerId == push.UserId && s.NoteId != null && (s.ExpiresAt == null || s.ExpiresAt > push.Now))
                             .Select(s => s.NoteId)
                             .FirstOrDefaultAsync(cancellationToken);

        return noteId is {} id && await GetNote(push, id, cancellationToken) is {} note
                   ? (note, note.Shares.Single(s => s.Id == shareId))
                   : null;
    }

    /// <summary>
    ///     An open invitation of the user with the owner's note and the owner, or null when it was withdrawn, answered on another device, or is over.
    /// </summary>
    private async Task<ShareDbo?> GetInvitation(PushState push, uint shareId, CancellationToken cancellationToken)
    {
        var share = await db.Shares
                            .AsTracking()
                            .Include(s => s.Note!)
                            .ThenInclude(n => n.Entries)
                            .FirstOrDefaultAsync(s => s.Id == shareId
                                                   && s.RecipientId == push.UserId
                                                   && s.State == ShareState.Waiting
                                                   && s.Note!.DeletedAt == null
                                                   && (s.ExpiresAt == null || s.ExpiresAt > push.Now),
                                                 cancellationToken);

        if (share is not null)
            await linkedNotes.LoadUsers(push, [share.Note!.UserId], cancellationToken);

        return share;
    }

    /// <summary>
    ///     Finishes an invitation that the user accepts: their note, and the notice for the owner.
    /// </summary>
    private async Task<ShareAcceptResponse> Accept(PushState push, NoteDbo origin, ShareDbo share, CancellationToken cancellationToken)
    {
        var note = await CreateNote(push, origin, cancellationToken);
        share.State         = ShareState.Accepted;
        share.RecipientNote = note;
        share.AcceptedAt    = push.Now;
        share.ExpiresAt     = null;
        await DeleteNotices(push, [share.Id], cancellationToken);

        var owner = push.Others[origin.UserId];
        origin.Revision = owner.GetRevision();
        linkedNotes.AddNotice(owner,
                              NoticeKind.ShareAccepted,
                              push.User.UserName,
                              origin.Title,
                              origin.Id);

        return new() { NoteId = note.Id };
    }

    /// <summary>
    ///     The open invitations of someone to a note, the one that reached them first. The others are to their name, and never arrived (<see cref="Invite" />): without
    ///     them the owner would see the same name twice, as accepted and as waiting.
    /// </summary>
    private static List<ShareDbo> GetInvitations(NoteDbo note, UserDbo user)
        => note.Shares
               .Where(s => s.State is ShareState.Waiting && (s.RecipientId == user.Id || s.RecipientId is null && UserDbo.Normalize(s.RecipientName) == user.NormalizedUserName))
               .OrderBy(s => s.RecipientId is null)
               .ToList();

    private static bool IsOver(ShareDbo share, DateTime now)
        => share.ExpiresAt <= now;

    /// <summary>
    ///     A link that works, by its secret part.
    /// </summary>
    private Task<ShareLinkDbo?> FindLink(string token, bool isPublic, DateTime now, CancellationToken cancellationToken)
        => db.ShareLinks.FirstOrDefaultAsync(l => l.Token == token && l.IsPublic == isPublic && l.Note!.DeletedAt == null && (l.ExpiresAt == null || l.ExpiresAt > now), cancellationToken);

    /// <summary>
    ///     One of the user's own links with its note, tracked, or null when it is gone.
    /// </summary>
    private Task<ShareLinkDbo?> GetOwnLink(PushState push, uint linkId, CancellationToken cancellationToken)
        => db.ShareLinks
             .AsTracking()
             .Include(l => l.Note)
             .FirstOrDefaultAsync(l => l.Id == linkId && l.Note!.UserId == push.UserId && (l.ExpiresAt == null || l.ExpiresAt > push.Now), cancellationToken);

    /// <summary>
    ///     The user's own note of a sharing: a copy of the owner's, on top of their notes. It begins its history here.
    /// </summary>
    private async Task<NoteDbo> CreateNote(PushState push, NoteDbo origin, CancellationToken cancellationToken)
    {
        await versions.FindVersion(push,
                                   [],
                                   [],
                                   [],
                                   [],
                                   cancellationToken);

        var sortKeys = await db.Notes
                               .Where(n => n.UserId == push.UserId && n.DeletedAt == null && !n.Pinned)
                               .Select(n => n.SortKey)
                               .ToListAsync(cancellationToken);

        var note = new NoteDbo
        {
            Id        = Guid.CreateVersion7(time.GetUtcNow()),
            UserId    = push.UserId,
            SortKey   = SortKeys.GetBetween(null, sortKeys.Order(StringComparer.Ordinal)),
            Revision  = push.GetRevision(),
            CreatedAt = push.Now,
            UpdatedAt = push.Now
        };

        NoteContent.Copy(origin, note);
        db.Notes.Add(note);
        versions.Record(push, note, VersionChangeKind.Created, null);
        return note;
    }

    private Task<int> DeleteNotices(PushState push, List<uint> shareIds, CancellationToken cancellationToken)
        => db.Notices.Where(n => n.UserId == push.UserId && n.ShareId != null && shareIds.Contains(n.ShareId.Value)).ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    ///     The name that the owner knows someone by.
    /// </summary>
    private static string GetName(PushState push, ShareDbo share)
        => share is { State: ShareState.Accepted, RecipientId: {} recipientId }
               ? push.Others[recipientId].User.UserName
               : share.RecipientName;

    private static string GetNormalizedName(PushState push, ShareDbo share)
        => UserDbo.Normalize(GetName(push, share));

    private static ShareData ToData(PushState push, ShareDbo share)
        => new()
        {
            Id         = share.Id,
            NoteId     = share.NoteId!.Value,
            UserName   = GetName(push, share),
            CanEdit    = share.CanEdit,
            Accepted   = share.State is ShareState.Accepted,
            CreatedAt  = share.CreatedAt,
            ExpiresAt  = share.ExpiresAt,
            AcceptedAt = share.AcceptedAt
        };

    private static ShareLinkData ToData(ShareLinkDbo link)
        => new()
        {
            Id           = link.Id,
            NoteId       = link.NoteId,
            Token        = link.Token,
            IsPublic     = link.IsPublic,
            CanEdit      = link.CanEdit,
            SingleUse    = link.SingleUse,
            CreatedAt    = link.CreatedAt,
            ExpiresAt    = link.ExpiresAt,
            OpenCount    = link.OpenCount,
            LastOpenedAt = link.LastOpenedAt
        };

    private static PublicNoteData ToPublicData(NoteDbo note)
    {
        return new()
        {
            Type  = note.Type,
            Title = note.Title,
            Text  = note.Text,
            Items = SyncMaps.ToItemData(note)?.Select(ToItem).ToList()
        };

        PublicItemData ToItem(ChecklistItemData item)
            => new()
            {
                Text     = item.Text,
                Checked  = item.Checked,
                Children = item.Children.Select(ToItem).ToList()
            };
    }
    #endregion
}