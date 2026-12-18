using Notes.API.Models.Responses.History;

namespace Notes.API.Interfaces;

/// <summary>
///     Reads the note history. <see cref="ISyncService" /> records it as pushes apply note changes.
/// </summary>
public interface IHistoryService
{
    /// <summary>
    ///     The user's note versions written after <paramref name="since" />, or all of them when the client must start over, one page at a time.
    /// </summary>
    /// <returns>Null when the user no longer exists.</returns>
    Task<HistoryPullResponse?> Pull(uint userId, long since, CancellationToken cancellationToken);
}
