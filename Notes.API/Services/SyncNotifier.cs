using Notes.API.Interfaces;

namespace Notes.API.Services;

public class SyncNotifier : ISyncNotifier
{
    /// <summary>
    ///     Far more than the pages one person has open, connections of a lost network that didn't end yet included.
    /// </summary>
    public const int MaxListenersPerUser = 50;

    private readonly Lock                             _lock      = new();
    private readonly Dictionary<uint, List<Listener>> _listeners = [];

    public ISyncListener? Listen(uint userId)
    {
        lock (_lock)
        {
            if (!_listeners.TryGetValue(userId, out var listeners))
                _listeners[userId] = listeners = [];

            if (listeners.Count >= MaxListenersPerUser)
                return null;

            var listener = new Listener(this, userId);
            listeners.Add(listener);
            return listener;
        }
    }

    public void Notify(uint userId)
    {
        lock (_lock)
        {
            foreach (var listener in _listeners.GetValueOrDefault(userId) ?? [])
                listener.Wake();
        }
    }

    public void NotifyAll()
    {
        lock (_lock)
        {
            foreach (var listener in _listeners.Values.SelectMany(l => l))
                listener.Wake();
        }
    }

    private void Remove(Listener listener)
    {
        lock (_lock)
        {
            if (!_listeners.TryGetValue(listener.UserId, out var listeners) || !listeners.Remove(listener))
                return;

            if (listeners.Count == 0)
                _listeners.Remove(listener.UserId);

            listener.Close();
        }
    }

    /// <summary>
    ///     Waking and closing it happen inside the notifier's lock.
    /// </summary>
    private sealed class Listener(SyncNotifier notifier, uint userId) : ISyncListener
    {
        public uint UserId => userId;

        // Holds one wake at most: what woke it more often is read in one go
        private readonly SemaphoreSlim _wakes = new(0, 1);

        public Task Wait(TimeSpan timeout, CancellationToken cancellationToken)
            => _wakes.WaitAsync(timeout, cancellationToken);

        public void Dispose()
            => notifier.Remove(this);

        public void Wake()
        {
            if (_wakes.CurrentCount == 0)
                _wakes.Release();
        }

        public void Close()
            => _wakes.Dispose();
    }
}
