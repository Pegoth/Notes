namespace Notes.API.Interfaces;

/// <summary>
///     One open connection of <see cref="ISyncNotifier" />.
/// </summary>
public interface ISyncListener : IDisposable
{
    /// <summary>
    ///     Waits until the connection is woken, or <paramref name="timeout" /> has passed. Returns at once when it was woken since the last wait, however many times.
    /// </summary>
    Task Wait(TimeSpan timeout, CancellationToken cancellationToken);
}
