using Notes.API.Models.Responses.History;

namespace Notes.API.Interfaces;

/// <summary>
///     Reads the history. <see cref="ISyncService" /> records it as pushes apply changes.
/// </summary>
public interface IHistoryService
{
    /// <summary>
    ///     What was written to the user's versions after <paramref name="since" />, oldest first, or the newest page of the whole history when the client must start over.
    /// </summary>
    /// <returns>Null when the user no longer exists.</returns>
    Task<HistoryPullResponse?> Pull(uint userId, long since, CancellationToken cancellationToken);

    /// <summary>
    ///     A page of the versions older than <paramref name="before" />, newest first.
    /// </summary>
    /// <returns>Null when the user no longer exists.</returns>
    Task<HistoryPullResponse?> PullOlder(uint userId, long before, CancellationToken cancellationToken);
}