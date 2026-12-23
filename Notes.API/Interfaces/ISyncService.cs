using Notes.API.Models.Requests.Sync;
using Notes.API.Models.Responses.Sync;

namespace Notes.API.Interfaces;

/// <summary>
///     The server side of sync: an optimistic-concurrency store keyed by revision. All merge policy lives in the client.
/// </summary>
public interface ISyncService
{
    /// <summary>
    ///     The user's groups and notes changed after <paramref name="since" />, tombstones included, or every live one when a full sync is needed. With the notices for
    ///     the device of <paramref name="sessionId" />.
    /// </summary>
    /// <returns>Null when the user no longer exists.</returns>
    Task<SyncPullResponse?> Pull(uint userId, uint sessionId, long since, CancellationToken cancellationToken);

    /// <summary>
    ///     Applies the changes in one transaction, groups first, and returns one result per change. Applied note changes are recorded in the history,
    ///     with the device of <paramref name="sessionId" />.
    /// </summary>
    /// <returns>Null when the user no longer exists.</returns>
    Task<SyncPushResponse?> Push(uint userId, uint sessionId, SyncPushRequest request, CancellationToken cancellationToken);

    /// <summary>
    ///     The user's sync revision, for a connection that has been open for a while and must check its session itself.
    /// </summary>
    /// <returns>Null when the session is gone or expired, or its device is waiting to be erased.</returns>
    Task<long?> GetRevision(uint userId, uint sessionId, CancellationToken cancellationToken);
}