using Notes.Persistence.Models;

namespace Notes.API.Models.Sync;

/// <summary>
///     What the changes of one user's data share within a transaction: those of a push, or what the change of another user does to the notes they share.
/// </summary>
/// <param name="user">The user whose data changes, tracked.</param>
/// <param name="now">The time of the transaction.</param>
/// <param name="session">The user's session that makes the change. Null when it was revoked meanwhile, and for changes by another user.</param>
/// <param name="author">The other user who makes the change. Null for the user's own changes.</param>
public sealed class PushState(UserDbo user, DateTime now, PushSession? session, UserDbo? author = null)
{
    public uint UserId => user.Id;

    public UserDbo User => user;

    public DateTime Now => now;

    public PushSession? Session => session;

    public UserDbo? Author => author;

    /// <summary>
    ///     The version that gets the changes, tracked. Null until the first change when that starts a new one.
    /// </summary>
    public VersionDbo? Version { get; set; }

    /// <summary>
    ///     What <see cref="Version" /> did to the notes that may change, tracked.
    /// </summary>
    public Dictionary<Guid, VersionNoteDbo> NoteChanges { get; } = [];

    /// <summary>
    ///     What <see cref="Version" /> did to the groups that may change, tracked.
    /// </summary>
    public Dictionary<Guid, VersionGroupDbo> GroupChanges { get; } = [];

    /// <summary>
    ///     Notes that left a group deleted by this push, with their revision before that.
    /// </summary>
    public Dictionary<Guid, long> MovedNotes { get; } = [];

    /// <summary>
    ///     The same for the other users whose notes this changes too, by their id.
    /// </summary>
    public Dictionary<uint, PushState> Others { get; } = [];

    /// <summary>
    ///     The revision of the changes, or null while nothing was applied.
    /// </summary>
    public long? NewRevision { get; private set; }

    /// <summary>
    ///     The revision of the changes. The first call takes the user's next sync revision.
    /// </summary>
    public long GetRevision()
        => NewRevision ??= ++user.SyncRevision;

    /// <summary>
    ///     Whether the version was made by the same session, or by the same other user.
    /// </summary>
    public bool IsMadeByAuthor(VersionDbo version)
        => author is not null
               ? version.AuthorId == author.Id
               : session is not null && version.SessionId == session.Id;
}