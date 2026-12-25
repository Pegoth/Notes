using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Connections;
using Notes.API.Models.Requests.Connections;
using Notes.API.Models.Requests.Connections.Sub;
using Notes.API.Models.Responses.Connections.Sub;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Services;

/// <summary>
///     The connected AI apps of a user: what they may do, and the approvals on their way back to the authorization endpoint.
/// </summary>
public class ConnectionService(NotesDbContext db, ISessionService sessions, IMemoryCache cache, McpConfig config, TimeProvider time)
{
    private const int TicketBytes = 32;

    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(5);

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    #region Reading
    /// <summary>
    ///     The user's groups in their order.
    /// </summary>
    public async Task<ConnectionGroupOptionData[]> GetGroups(uint userId, CancellationToken cancellationToken)
    {
        var groups = await db.Groups
                             .Where(g => g.UserId == userId && g.DeletedAt == null)
                             .Select(g => new
                              {
                                  g.Id,
                                  g.Name,
                                  g.SortKey
                              })
                             .ToListAsync(cancellationToken);

        return groups.OrderBy(g => g.SortKey, StringComparer.Ordinal)
                     .ThenBy(g => g.Id)
                     .Select(g => new ConnectionGroupOptionData
                      {
                          Id   = g.Id,
                          Name = g.Name
                      })
                     .ToArray();
    }

    /// <summary>
    ///     The user's connections, most recently used first.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="clientId">Only the connections of this AI app, or null for all.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task<ConnectionData[]> GetConnections(uint userId, string? clientId, CancellationToken cancellationToken)
        => GetConnections(db.Connections.Where(c => c.Session!.UserId == userId && (clientId == null || c.ClientId == clientId)), userId, cancellationToken);

    public async Task<ConnectionData?> GetConnection(uint userId, uint id, CancellationToken cancellationToken)
        => (await GetConnections(db.Connections.Where(c => c.SessionId == id && c.Session!.UserId == userId), userId, cancellationToken)).FirstOrDefault();

    private async Task<ConnectionData[]> GetConnections(IQueryable<ConnectionDbo> query, uint userId, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var connections = await query.Where(c => c.Session!.ExpiresAt > now)
                                     .Include(c => c.Session)
                                     .Include(c => c.Groups)
                                     .OrderByDescending(c => c.Session!.LastSeenAt)
                                     .ThenByDescending(c => c.SessionId)
                                     .ToListAsync(cancellationToken);

        if (connections.Count == 0)
            return [];

        var groupIds    = (await GetGroupIds(userId, cancellationToken)).ToHashSet();
        var clientNames = config.GetClients().ToDictionary(c => c.Id, c => c.Name);
        return connections.Select(c => new ConnectionData
                           {
                               Id       = c.SessionId,
                               Name     = c.Session!.DeviceName ?? "",
                               ClientId = c.ClientId,
                               ClientName = c.ClientId is null
                                                ? null
                                                : clientNames.GetValueOrDefault(c.ClientId, c.ClientId),
                               Permissions = new()
                               {
                                   Actions     = c.Actions.Order().ToArray(),
                                   OtherGroups = c.OtherGroups,
                                   Ungrouped   = c.Ungrouped,
                                   Groups = c.Groups
                                             .Where(g => groupIds.Contains(g.GroupId))
                                             .Select(g => new ConnectionGroupData
                                              {
                                                  GroupId = g.GroupId,
                                                  Access  = g.Access
                                              })
                                             .ToArray()
                               },
                               CreatedAt  = c.Session.CreatedAt,
                               LastSeenAt = c.Session.LastSeenAt,
                               ExpiresAt  = c.Session.ExpiresAt
                           })
                          .ToArray();
    }

    private Task<List<Guid>> GetGroupIds(uint userId, CancellationToken cancellationToken)
        => db.Groups
             .Where(g => g.UserId == userId && g.DeletedAt == null)
             .Select(g => g.Id)
             .ToListAsync(cancellationToken);
    #endregion

    #region Approving
    /// <summary>
    ///     Remembers the user's approval and returns the ticket that the authorization endpoint trades it for.
    /// </summary>
    public string CreateTicket(uint userId, uint sessionId, ConnectionApproveRequest request)
    {
        var id = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TicketBytes));
        cache.Set(GetTicketKey(id),
                  new ConnectionTicket
                  {
                      UserId        = userId,
                      SessionId     = sessionId,
                      ClientId      = request.ClientId,
                      RedirectUri   = request.RedirectUri,
                      CodeChallenge = request.CodeChallenge,
                      Name          = request.Name.Trim(),
                      Permissions   = request.Permissions,
                      ExpiresAt     = UtcNow + TicketLifetime
                  },
                  TicketLifetime);

        return id;
    }

    /// <summary>
    ///     Uses up the ticket. Null when it is unknown, used, expired, or was given for another session or request.
    /// </summary>
    public ConnectionTicket? TakeTicket
    (
        string  id,
        uint    userId,
        uint    sessionId,
        string? clientId,
        string? redirectUri,
        string? codeChallenge
    )
    {
        if (!cache.TryGetValue(GetTicketKey(id), out ConnectionTicket? ticket)
         || ticket is null
         || ticket.UserId != userId
         || ticket.SessionId != sessionId
         || ticket.ClientId != clientId
         || ticket.RedirectUri != redirectUri
         || ticket.CodeChallenge != codeChallenge
         || ticket.ExpiresAt <= UtcNow
         || !ticket.TryTake())
            return null;

        cache.Remove(GetTicketKey(id));
        return ticket;
    }

    private static string GetTicketKey(string id)
        => $"connection-ticket:{id}";

    /// <summary>
    ///     Creates the connection of an approved OAuth request. It replaces the user's earlier connections of the same app and name.
    /// </summary>
    /// <returns>The connection's session id, or null when the session that approved it was logged out meanwhile.</returns>
    public async Task<uint?> Connect(ConnectionTicket ticket, string authorizationId, CancellationToken cancellationToken)
    {
        var replaced = await db.Connections
                               .Where(c => c.Session!.UserId == ticket.UserId && c.ClientId == ticket.ClientId && c.Session.DeviceName == ticket.Name)
                               .Select(c => c.SessionId)
                               .ToListAsync(cancellationToken);

        var connection = new ConnectionDbo
        {
            ClientId        = ticket.ClientId,
            AuthorizationId = authorizationId
        };

        await SetPermissions(connection, ticket.UserId, ticket.Permissions, cancellationToken);
        var session = await sessions.CreateConnection(ticket.UserId,
                                                      ticket.SessionId,
                                                      ticket.Name,
                                                      connection,
                                                      replaced,
                                                      cancellationToken);

        if (session is null)
            return null;

        if (replaced.Count > 0)
            await sessions.Revoke(s => replaced.Contains(s.Id), cancellationToken);

        return session.SessionId;
    }

    /// <summary>
    ///     Creates a connection that an AI app uses with a token instead of OAuth.
    /// </summary>
    /// <returns>The connection's session id and the token, which can't be read again, or null when the session that asks for it was logged out meanwhile.</returns>
    public async Task<(uint Id, string Token)?> CreateAccessToken(uint userId, uint sessionId, string name, ConnectionPermissionsData permissions, CancellationToken cancellationToken)
    {
        var connection = new ConnectionDbo();
        await SetPermissions(connection, userId, permissions, cancellationToken);

        var session = await sessions.CreateConnection(userId,
                                                      sessionId,
                                                      name.Trim(),
                                                      connection,
                                                      [],
                                                      cancellationToken);

        return session is null
                   ? null
                   : (session.SessionId, ConnectorDefaults.AccessTokenPrefix + session.Token);
    }
    #endregion

    #region Changing
    /// <summary>
    ///     Renames a connection and replaces its permissions, which apply from its next request.
    /// </summary>
    /// <returns>False when the user has no such connection.</returns>
    public async Task<bool> Update(uint userId, uint id, string name, ConnectionPermissionsData permissions, CancellationToken cancellationToken)
    {
        var connection = await db.Connections
                                 .AsTracking()
                                 .Include(c => c.Session)
                                 .Include(c => c.Groups)
                                 .FirstOrDefaultAsync(c => c.SessionId == id && c.Session!.UserId == userId, cancellationToken);

        if (connection is null)
            return false;

        connection.Session!.DeviceName = name.Trim();
        await SetPermissions(connection, userId, permissions, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    ///     Keeps the stored access of groups that are gone, because their old note versions still follow it. Ids that aren't the user's groups are ignored.
    /// </summary>
    private async Task SetPermissions(ConnectionDbo connection, uint userId, ConnectionPermissionsData permissions, CancellationToken cancellationToken)
    {
        var groupIds = (await GetGroupIds(userId, cancellationToken)).ToHashSet();
        var access   = permissions.Groups.Where(g => groupIds.Contains(g.GroupId)).ToDictionary(g => g.GroupId, g => g.Access);

        connection.Actions     = permissions.Actions.Distinct().Order().ToList();
        connection.OtherGroups = permissions.OtherGroups;
        connection.Ungrouped   = permissions.Ungrouped;

        foreach (var stored in connection.Groups.Where(g => groupIds.Contains(g.GroupId)).ToList())
            if (access.Remove(stored.GroupId, out var changed))
                stored.Access = changed;
            else
                connection.Groups.Remove(stored);

        foreach (var (groupId, added) in access)
            connection.Groups.Add(new()
            {
                GroupId = groupId,
                Access  = added
            });
    }
    #endregion
}