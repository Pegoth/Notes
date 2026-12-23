namespace Notes.API.Interfaces;

/// <summary>
///     Knows the pages that are open right now (<c>GET /api/Sync/Events</c>), and wakes them when they may have something to do. It says nothing about what changed: a woken
///     connection reads that itself.
/// </summary>
public interface ISyncNotifier
{
    /// <summary>
    ///     Adds an open connection of the user. Dispose it when the connection ends.
    /// </summary>
    /// <returns>Null when the user already has too many.</returns>
    ISyncListener? Listen(uint userId);

    /// <summary>
    ///     Wakes the user's connections. Call it after something of the user's was committed with a new revision.
    /// </summary>
    void Notify(uint userId);

    /// <summary>
    ///     Wakes every connection. Call it after sessions or users changed, so those whose session is gone end.
    /// </summary>
    void NotifyAll();
}
