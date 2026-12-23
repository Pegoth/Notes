using Microsoft.EntityFrameworkCore;
using Notes.API.Interfaces;
using Notes.API.Models.Sync;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Services;

/// <summary>
///     Keeps the notes of a sharing alike, and ends sharings. Everyone who shares a note has a row of their own, so for sync, history and everything else it is an ordinary
///     note of theirs. A change of one is copied to the others in the same transaction, so they are never different, and each user's own revisions tell their devices.
///     All of this runs inside the caller's immediate transaction, on tracked notes (<see cref="Extensions" />, <c>IncludeSharing</c>). The caller saves, commits, and then
///     calls <see cref="NotifyOthers" />.
/// </summary>
public class LinkedNotesService(NotesDbContext db, VersionRecorder versions, ISyncNotifier notifier)
{
    /// <summary>
    ///     Loads the notes that are linked to these, and their users, before the first change.
    /// </summary>
    public async Task Load(PushState push, IReadOnlyCollection<NoteDbo> notes, CancellationToken cancellationToken)
    {
        // The owner's note, which every other one of a sharing leads to
        var originIds = notes.Select(n => n.ReceivedShare is { State: ShareState.Accepted } received
                                              ? received.NoteId
                                              : n.Shares.Count > 0
                                                  ? n.Id
                                                  : null)
                             .OfType<Guid>()
                             .Distinct()
                             .ToList();

        if (originIds.Count == 0)
            return;

        // The change tracker connects them
        var linked = await db.Notes
                             .AsTracking()
                             .Include(n => n.Entries)
                             .IncludeSharing()
                             .Where(n => originIds.Contains(n.Id)
                                      || n.ReceivedShare != null
                                      && n.ReceivedShare.State == ShareState.Accepted
                                      && n.ReceivedShare.NoteId != null
                                      && originIds.Contains(n.ReceivedShare.NoteId.Value))
                             .ToListAsync(cancellationToken);

        // Who was only invited has no note yet
        await LoadUsers(push, linked.Select(n => n.UserId).Concat(linked.SelectMany(n => n.Shares).Select(s => s.RecipientId).OfType<uint>()), cancellationToken);

        foreach (var other in push.Others.Values)
        {
            var noteIds = linked.Where(n => n.UserId == other.UserId).Select(n => n.Id).ToList();
            if (noteIds.Count == 0)
                continue;

            await versions.FindVersion(other,
                                       noteIds,
                                       [],
                                       [],
                                       [],
                                       cancellationToken);

            await versions.LoadNoteChanges(other, noteIds, cancellationToken);
        }
    }

    /// <summary>
    ///     Adds other users whose data the change touches.
    /// </summary>
    public async Task LoadUsers(PushState push, IEnumerable<uint> userIds, CancellationToken cancellationToken)
    {
        var missing = userIds.Where(id => id != push.UserId && !push.Others.ContainsKey(id)).Distinct().ToList();
        if (missing.Count == 0)
            return;

        foreach (var user in await db.Users.AsTracking().Where(u => missing.Contains(u.Id)).ToListAsync(cancellationToken))
            push.Others[user.Id] = new(user, push.Now, null, push.User);
    }

    /// <summary>
    ///     Copies the content of a note that the user just changed to the notes it is shared as.
    /// </summary>
    public void CopyContent(PushState push, NoteDbo note)
    {
        var origin = note.ReceivedShare is { State: ShareState.Accepted } received
                         ? received.Note!
                         : note;

        foreach (var target in origin.Shares.Where(s => s.State is ShareState.Accepted).Select(s => s.RecipientNote!).Prepend(origin))
        {
            if (target == note)
                continue;

            var other  = push.Others[target.UserId];
            var before = HistoryMaps.ToSnapshot(target);
            NoteContent.Copy(note, target);
            target.UpdatedAt = push.Now;
            target.Revision  = other.GetRevision();
            versions.Record(other, target, VersionChangeKind.Edited, before);
        }
    }

    /// <summary>
    ///     Ends everything about a note that is being deleted: the user no longer shares it, and no longer has it from someone else. Call it while the note still has its title.
    /// </summary>
    /// <param name="push">The change.</param>
    /// <param name="note">The note.</param>
    /// <param name="reason">Why the user's own sharings end.</param>
    public void EndAll(PushState push, NoteDbo note, ShareEndReason reason)
    {
        if (note.ReceivedShare is not null)
            Leave(push, note);

        foreach (var share in note.Shares.ToList())
            End(push, note, share, reason);

        // Orphans of a required relationship, so EF deletes them
        note.ShareLinks.Clear();
    }

    /// <summary>
    ///     Ends one sharing of the user's note. The recipient keeps theirs until they decide what happens to it. An invitation disappears. The note itself gets no new
    ///     revision here.
    /// </summary>
    public void End(PushState push, NoteDbo note, ShareDbo share, ShareEndReason reason)
    {
        note.Shares.Remove(share);
        if (share.State is not ShareState.Accepted)
        {
            // The notice goes with it, and the revision tells the recipient's pages
            db.Shares.Remove(share);
            if (share.RecipientId is {} recipientId)
                push.Others[recipientId].GetRevision();

            return;
        }

        var recipientNote = share.RecipientNote!;
        var other         = push.Others[recipientNote.UserId];
        share.NoteId           = null;
        share.State            = ShareState.Ended;
        share.EndReason        = reason;
        share.OwnerName        = push.User.UserName;
        recipientNote.Revision = other.GetRevision();
        AddNotice(other,
                  NoticeKind.ShareEnded,
                  push.User.UserName,
                  note.Title,
                  recipientNote.Id,
                  share);
    }

    /// <summary>
    ///     Makes a received note the user's own, or takes it out of the sharing before it is deleted. If it was still shared, the owner gets a notice.
    /// </summary>
    public void Leave(PushState push, NoteDbo note)
    {
        var share = note.ReceivedShare!;
        if (share is { State: ShareState.Accepted, Note: {} origin })
        {
            var owner = push.Others[origin.UserId];
            origin.Shares.Remove(share);
            origin.Revision = owner.GetRevision();
            AddNotice(owner,
                      NoticeKind.ShareLeft,
                      push.User.UserName,
                      note.Title,
                      origin.Id);
        }

        note.ReceivedShare = null;
        db.Shares.Remove(share);
    }

    /// <summary>
    ///     Leaves a notice about a shared note, and gives its user a new revision, so their pages load it.
    /// </summary>
    /// <param name="user">Who gets the notice.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="userName">The other user, or null when nobody knows who it was.</param>
    /// <param name="noteTitle">The note's title.</param>
    /// <param name="noteId">The note of who gets the notice.</param>
    /// <param name="share">The sharing that the notice's buttons need. The notice is deleted with it.</param>
    public void AddNotice
    (
        PushState  user,
        NoticeKind kind,
        string?    userName,
        string     noteTitle,
        Guid?      noteId = null,
        ShareDbo?  share  = null
    )
    {
        user.GetRevision();
        db.Notices.Add(new()
        {
            UserId    = user.UserId,
            Kind      = kind,
            CreatedAt = user.Now,
            UpdatedAt = user.Now,
            UserName  = userName,
            NoteTitle = noteTitle,
            NoteId    = noteId,
            Share     = share
        });
    }

    /// <summary>
    ///     Tells the open pages of the other users whose data changed, after the commit.
    /// </summary>
    public void NotifyOthers(PushState push)
    {
        foreach (var other in push.Others.Values)
            if (other.NewRevision is not null)
                notifier.Notify(other.UserId);
    }
}