using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Responses.History;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Services;

public class HistoryService
(
    NotesDbContext                 db,
    IOptionsMonitor<HistoryConfig> config,
    ILogger<HistoryService>        logger
) : IHistoryService
{
    #region Limits
    public const int  MaxVersionsPerPull   = 200;
    public const long MaxCharactersPerPull = 4_000_000;
    #endregion

    public async Task<HistoryPullResponse?> Pull(uint userId, long since, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("history.pull");

        // One snapshot, so the cursor, the floor and the versions match
        await using var transaction = await db.Database.BeginDeferredTransactionAsync(cancellationToken);

        var user = await db.Users
                           .Where(u => u.Id == userId)
                           .Select(u => new
                            {
                                u.SyncRevision,
                                u.PurgedRevision,
                                u.HistoryFloor
                            })
                           .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
            return null;

        // A cursor ahead of the server means the database was restored
        var full = since == 0 || since > user.SyncRevision;
        var from = full
                       ? 0
                       : since;

        var (page, more) = await GetPage(userId, from, cancellationToken);

        var response = new HistoryPullResponse
        {
            Cursor = more
                         ? page[^1].Revision
                         : user.SyncRevision,
            Full               = full,
            More               = more,
            Floor              = user.HistoryFloor,
            PurgedRevision     = user.PurgedRevision,
            MergeWithinMinutes = config.CurrentValue.MergeWithinMinutes ?? SyncService.DefaultMergeWithinMinutes,
            Versions           = page.Select(HistoryMaps.ToData).ToArray()
        };

        activity?.SetTag("user.id", userId);
        activity?.SetTag("full", full);
        activity?.SetTag("versions", response.Versions.Length);
        logger.LogDebug("User {UserId} pulled {Versions} note versions since {Since} (full: {Full}, more: {More}, cursor: {Cursor}).",
                        userId,
                        response.Versions.Length,
                        since,
                        full,
                        more,
                        response.Cursor);

        return response;
    }

    /// <summary>
    ///     The versions after <paramref name="from" /> in whole revisions, so a cursor between pages never splits one. A push has at most
    ///     <see cref="SyncService.MaxChangesPerPush" /> changes, so a revision has at most that many versions.
    /// </summary>
    private async Task<(List<NoteVersionDbo> Page, bool More)> GetPage(uint userId, long from, CancellationToken cancellationToken)
    {
        var rows = await db.NoteVersions
                           .Where(v => v.UserId == userId && v.Revision > from)
                           .OrderBy(v => v.Revision)
                           .ThenBy(v => v.Id)
                           .Take(MaxVersionsPerPull + 1)
                           .ToListAsync(cancellationToken);

        var  page = new List<NoteVersionDbo>();
        long size = 0;
        for (var i = 0; i < rows.Count;)
        {
            var  revision     = rows[i].Revision;
            var  end          = i;
            long revisionSize = 0;
            while (end < rows.Count && rows[end].Revision == revision)
                revisionSize += HistoryMaps.GetSize(rows[end++]);

            // The last revision may go on past the rows read
            var complete = end < rows.Count || rows.Count <= MaxVersionsPerPull;
            if (page.Count > 0 && (!complete || page.Count + end - i > MaxVersionsPerPull || size + revisionSize > MaxCharactersPerPull))
                return (page, true);

            if (!complete)
            {
                // Only when one revision has more versions than a page: send it whole
                page.AddRange(await db.NoteVersions
                                      .Where(v => v.UserId == userId && v.Revision == revision)
                                      .OrderBy(v => v.Id)
                                      .ToListAsync(cancellationToken));

                return (page, await db.NoteVersions.AnyAsync(v => v.UserId == userId && v.Revision > revision, cancellationToken));
            }

            page.AddRange(rows[i..end]);
            size += revisionSize;
            i    =  end;
        }

        return (page, false);
    }
}
