using Notes.API.Models.Requests.Connections.Sub;

namespace Notes.API.Models.Connections;

/// <summary>
///     The user's approval of one OAuth request, kept in memory until the browser is back at the authorization endpoint.
/// </summary>
public sealed class ConnectionTicket
{
    public required uint UserId { get; init; }

    public required uint SessionId { get; init; }

    public required string ClientId { get; init; }

    public required string RedirectUri { get; init; }

    public required string CodeChallenge { get; init; }

    public required string Name { get; init; }

    public required ConnectionPermissionsData Permissions { get; init; }

    public required DateTime ExpiresAt { get; init; }

    private int _taken;

    /// <summary>
    ///     True for the first caller only.
    /// </summary>
    public bool TryTake()
        => Interlocked.Exchange(ref _taken, 1) == 0;
}
