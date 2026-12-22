using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     Keeps the messages that the API logs. Add it as an <see cref="ILoggerProvider" />.
/// </summary>
public sealed class LogCollector : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Messages { get; } = new();

    public void Dispose()
    {
    }

    public ILogger CreateLogger(string categoryName)
        => this;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        => null;

    public bool IsEnabled(LogLevel logLevel)
        => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Messages.Enqueue(formatter(state, exception));
}