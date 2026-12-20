using Microsoft.EntityFrameworkCore;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.History;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Services;

public class HistoryService(NotesDbContext db, ILogger<HistoryService> logger) : IHistoryService
{
    public Task<HistoryPullResponse?> Pull(uint userId, long since, CancellationToken cancellationToken)
        => Pull(userId, since, null, cancellationToken);

    public Task<HistoryPullResponse?> PullOlder(uint userId, long before, CancellationToken cancellationToken)
        => Pull(userId, 0, before, cancellationToken);

    private async Task<HistoryPullResponse?> Pull(uint userId, long since, long? before, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("history.pull");

        // One snapshot, so the cursor, the floor and the versions match
        await using var transaction = await db.Database.BeginDeferredTransactionAsync(cancellationToken);

        var user = await db.Users
                           .Where(u => u.Id == userId)
                           .Select(u => new
                            {
                                u.SyncRevision,
                                u.HistoryFloor
                            })
                           .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
            return null;

        // A cursor ahead of the server means the database was restored
        var full = before is null && (since == 0 || since > user.SyncRevision);
        var from = full
                       ? 0
                       : since;

        // Only the newest version ever changes, so the versions after a cursor are the newest ones, and in the order of their ids also in that of their revisions
        var newestFirst = full || before is not null;
        var versions    = db.Versions.Where(v => v.UserId == userId);
        if (before is not null)
            versions = versions.Where(v => v.Id < before);

        versions = newestFirst
                       ? versions.OrderByDescending(v => v.Id)
                       : versions.Where(v => v.Revision > from).OrderBy(v => v.Id);

        var (page, more) = await GetPage(versions, from, cancellationToken);
        var ids = page.Select(v => v.Id).ToList();

        var response = new HistoryPullResponse
        {
            Cursor = before is not null
                         ? null
                         : more && !full
                             ? page[^1].Revision
                             : user.SyncRevision,
            Full     = full,
            More     = more,
            Floor    = user.HistoryFloor,
            Versions = page.Select(HistoryMaps.ToData).ToArray(),
            Notes = (await db.VersionNotes.Where(c => ids.Contains(c.VersionId) && c.Revision > from).OrderBy(c => c.Id).ToListAsync(cancellationToken))
                   .Select(HistoryMaps.ToData)
                   .ToArray(),
            Groups = (await db.VersionGroups.Where(c => ids.Contains(c.VersionId) && c.Revision > from).OrderBy(c => c.Id).ToListAsync(cancellationToken))
                    .Select(HistoryMaps.ToData)
                    .ToArray()
        };

        activity?.SetTag("user.id", userId);
        activity?.SetTag("full", full);
        activity?.SetTag("versions", response.Versions.Length);
        logger.LogDebug("User {UserId} pulled {Versions} versions since {Since} or before {Before} (full: {Full}, more: {More}, cursor: {Cursor}).",
                        userId,
                        response.Versions.Length,
                        since,
                        before,
                        full,
                        more,
                        response.Cursor);

        return response;
    }

    /// <summary>
    ///     The first versions that fit in a page, at least one. A version is never split, so a client always has all of its changes.
    /// </summary>
    private async Task<(List<VersionDbo> Page, bool More)> GetPage(IQueryable<VersionDbo> versions, long from, CancellationToken cancellationToken)
    {
        var rows = await versions.Take(MaxVersionsPerPull + 1).ToListAsync(cancellationToken);
        var ids  = rows.Select(v => v.Id).ToList();

        // Measured in the database, so a long history isn't read only to be left for the next page
        var sizes = await db.VersionNotes
                            .Where(c => ids.Contains(c.VersionId) && c.Revision > from)
                            .GroupBy(c => c.VersionId)
                            .Select(g => new
                             {
                                 VersionId = g.Key,
                                 Size = g.Sum(c => ChangeOverhead
                                                 + (long) (c.Before!.Title ?? "").Length
                                                 + (c.Before.Text ?? "").Length
                                                 + (c.Before.Items ?? "").Length
                                                 + (c.After!.Title ?? "").Length
                                                 + (c.After.Text ?? "").Length
                                                 + (c.After.Items ?? "").Length)
                             })
                            .ToDictionaryAsync(g => g.VersionId, g => g.Size, cancellationToken);

        var  count = 0;
        long size  = 0;
        while (count < Math.Min(rows.Count, MaxVersionsPerPull))
        {
            size += sizes.GetValueOrDefault(rows[count].Id) + rows[count].GroupCount * ChangeOverhead;
            if (count > 0 && size > MaxCharactersPerPull)
                break;

            count++;
        }

        return (rows[..count], count < rows.Count);
    }

    #region Limits
    public const int  MaxVersionsPerPull   = 200;
    public const long MaxCharactersPerPull = 4_000_000;

    /// <summary>
    ///     About what a change takes in a response besides its content.
    /// </summary>
    private const int ChangeOverhead = 400;
    #endregion
}