using System.Net;
using System.Net.ServerSentEvents;
using System.Text.Json;
using Notes.API.Controllers;
using Notes.API.Models.Responses.Sync.Sub;

namespace Notes.API.Tests.Infrastructure;

/// <summary>
///     The connection that an open page keeps, to hear of changes.
/// </summary>
public sealed class EventStream : IDisposable
{
    /// <summary>
    ///     Shorter than the 25 seconds after which the server repeats itself, so what arrives was caused by the test.
    /// </summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HttpResponseMessage Response { get; }

    private readonly IAsyncEnumerator<SseItem<string>> _events;

    private Task<bool>? _next;

    private EventStream(HttpResponseMessage response, IAsyncEnumerator<SseItem<string>> events)
    {
        Response = response;
        _events  = events;
    }

    /// <summary>
    ///     Leaves like a closed page.
    /// </summary>
    public void Dispose()
        => Response.Dispose();

    public static async Task<EventStream> Open(HttpClient client)
    {
        var response = await client.GetAsync(SyncController.EventsPath, HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return new(response, SseParser.Create(await response.Content.ReadAsStreamAsync(Ct)).EnumerateAsync(Ct).GetAsyncEnumerator(Ct));
    }

    /// <summary>
    ///     Waits for the next revision, or returns null when the server ended the connection.
    /// </summary>
    public async Task<long?> Next()
    {
        _next ??= _events.MoveNextAsync().AsTask();
        var hasNext = await _next.WaitAsync(Timeout, Ct);
        _next = null;

        return hasNext
                   ? JsonSerializer.Deserialize<SyncEventData>(_events.Current.Data, TestExtensions.Json)!.Revision
                   : null;
    }

    /// <summary>
    ///     True when nothing comes for a moment.
    /// </summary>
    public async Task<bool> IsSilent()
    {
        _next ??= _events.MoveNextAsync().AsTask();
        return await Task.WhenAny(_next, Task.Delay(300, Ct)) != _next;
    }
}
