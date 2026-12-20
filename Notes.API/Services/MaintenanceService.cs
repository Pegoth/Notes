using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.Persistence;
using Notes.Persistence.Constants;
using Notes.Persistence.Models.Enums;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Notes.API.Services;

public class MaintenanceService
(
    ILogger<MaintenanceService>        logger,
    IOptionsMonitor<MaintenanceConfig> config,
    IOptionsMonitor<HistoryConfig>     historyConfig,
    IDbContextFactory<NotesDbContext>  dbFactory,
    TimeProvider                       time
) : BackgroundService, IMaintenanceService
{
    public const int DefaultIntervalInMinutes  = 60;
    public const int DefaultKeepDeletedForDays = 90;
    public const int DefaultKeepVersions       = 1000;

    private static readonly TimeSpan ErrorDelay = TimeSpan.FromMinutes(1);

    // Used OAuth tokens are kept this long, so a stolen one that is used again still ends the connection's tokens
    private static readonly TimeSpan KeepUsedOAuthTokensFor = TimeSpan.FromDays(14);

    // Sign-ins that never became a connection. Longer than one takes
    private static readonly TimeSpan KeepUnconnectedOAuthFor = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
            try
            {
                // Any config change ends the wait, so a new interval or Disable applies at once
                using var configChanged = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                using var registration  = config.OnChange(_ => configChanged.Cancel());

                // InfiniteTimeSpan (disabled) is -1 ms, so it must not count as due
                var delay = await GetDelay(stoppingToken);
                if (delay != Timeout.InfiniteTimeSpan && delay <= TimeSpan.Zero)
                {
                    await Run(stoppingToken);
                    continue;
                }

                try
                {
                    await Task.Delay(delay, time, configChanged.Token);
                }
                catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogInformation("Maintenance configuration changed.");
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Maintenance failed. Retrying in {ErrorDelay}.", ErrorDelay);
                await Task.Delay(ErrorDelay, time, stoppingToken);
            }
    }

    public async Task Run(CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.run");

        await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
        await DeleteExpiredSessions(db, cancellationToken);
        await DeleteOldOAuthTokens(db, cancellationToken);

        // First, because a note's tombstone goes only once its versions are gone
        await TrimHistory(db, cancellationToken);
        await PurgeTombstones(db, cancellationToken);

        await db.SetStateValue(StateKeys.LastMaintenance, time.GetUtcNow().UtcDateTime, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     How long until the next run is due. <see cref="Timeout.InfiniteTimeSpan" /> while disabled.
    /// </summary>
    private async Task<TimeSpan> GetDelay(CancellationToken cancellationToken)
    {
        var current = config.CurrentValue;
        if (current.Disable is true)
            return Timeout.InfiniteTimeSpan;

        DateTime? lastRun;
        await using (var db = await dbFactory.CreateDbContextAsync(cancellationToken))
        {
            lastRun = await db.GetStateValue<DateTime?>(StateKeys.LastMaintenance, null, cancellationToken);
        }

        if (lastRun is null)
            return TimeSpan.Zero;

        var interval = TimeSpan.FromMinutes(current.IntervalInMinutes ?? DefaultIntervalInMinutes);
        var delay    = lastRun.Value + interval - time.GetUtcNow().UtcDateTime;
        if (delay > TimeSpan.Zero)
            logger.LogInformation("Next maintenance in {Delay}.", delay);

        return delay;
    }

    #region Jobs
    private async Task DeleteExpiredSessions(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.delete_expired_sessions");

        var now     = time.GetUtcNow().UtcDateTime;
        var deleted = await db.Sessions.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);

        activity?.SetTag("deleted", deleted);
        logger.LogInformation("Deleted {Count} expired sessions.", deleted);
    }

    /// <summary>
    ///     Deletes the OAuth tokens that no longer work, and the tokens and authorizations whose connection is gone. Runs with <c>Mcp:Enabled</c> off too.
    /// </summary>
    private async Task DeleteOldOAuthTokens(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.delete_old_oauth_tokens");

        var now               = time.GetUtcNow().UtcDateTime;
        var usedBefore        = now - KeepUsedOAuthTokensFor;
        var unconnectedBefore = now - KeepUnconnectedOAuthFor;

        // Tokens first: they refer to their authorization
        var tokens = await db.Set<OpenIddictEntityFrameworkCoreToken>()
                             .Where(t => t.ExpirationDate <= now
                                      || t.Status != Statuses.Valid && t.CreationDate < usedBefore
                                      || t.CreationDate < unconnectedBefore && !db.Connections.Any(c => c.AuthorizationId == t.Authorization!.Id))
                             .ExecuteDeleteAsync(cancellationToken);

        var authorizations = await db.Set<OpenIddictEntityFrameworkCoreAuthorization>()
                                     .Where(a => a.CreationDate < unconnectedBefore && !db.Connections.Any(c => c.AuthorizationId == a.Id) && !a.Tokens.Any())
                                     .ExecuteDeleteAsync(cancellationToken);

        activity?.SetTag("tokens", tokens);
        activity?.SetTag("authorizations", authorizations);
        logger.LogInformation("Deleted {TokenCount} OAuth tokens and {AuthorizationCount} authorizations.", tokens, authorizations);
    }

    /// <summary>
    ///     Deletes group and note tombstones older than <c>Maintenance:KeepDeletedForDays</c>, except those of notes that still have versions: the note can be
    ///     restored until <see cref="TrimHistory" /> removes its last one. Raises the user's <c>PurgedRevision</c> to the highest purged revision, so clients with
    ///     an older cursor do a full sync instead of missing the deletes.
    /// </summary>
    private async Task PurgeTombstones(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.purge_tombstones");

        var keepFor = TimeSpan.FromDays(config.CurrentValue.KeepDeletedForDays ?? DefaultKeepDeletedForDays);
        var cutoff  = time.GetUtcNow().UtcDateTime - keepFor;

        var userIds = await db.Users
                              .Where(u => u.Groups.Any(g => g.DeletedAt < cutoff) || u.Notes.Any(n => n.DeletedAt < cutoff && !db.NoteVersions.Any(v => v.NoteId == n.Id)))
                              .Select(u => u.Id)
                              .ToListAsync(cancellationToken);

        var purged = 0;
        foreach (var userId in userIds)
        {
            // Immediate transaction, so a push sees the tombstones and PurgedRevision change together
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var groups = db.Groups.Where(g => g.UserId == userId && g.DeletedAt < cutoff);
            var notes  = db.Notes.Where(n => n.UserId == userId && n.DeletedAt < cutoff && !db.NoteVersions.Any(v => v.NoteId == n.Id));
            var highest = Math.Max(await groups.MaxAsync(g => (long?) g.Revision, cancellationToken) ?? 0,
                                   await notes.MaxAsync(n => (long?) n.Revision, cancellationToken) ?? 0);

            await db.Users
                    .Where(u => u.Id == userId && u.PurgedRevision < highest)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.PurgedRevision, highest), cancellationToken);

            purged += await notes.ExecuteDeleteAsync(cancellationToken);
            purged += await groups.ExecuteDeleteAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        activity?.SetTag("purged", purged);
        logger.LogInformation("Purged {Count} tombstones older than {Cutoff}.", purged, cutoff);
    }

    /// <summary>
    ///     Keeps each user's newest <c>History:KeepVersions</c> note versions and deletes the rest, whatever their age, except each note's newest one among those:
    ///     the note's next change is compared with it. That one goes too when it is the delete of a note that is still deleted. Raises the user's
    ///     <c>HistoryFloor</c> to the oldest version kept by the count, so clients drop the same versions from their copy.
    /// </summary>
    private async Task TrimHistory(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.trim_history");

        var keep = historyConfig.CurrentValue.KeepVersions ?? DefaultKeepVersions;

        // Clients always apply the floor, so it holds here too when the count alone has nothing to trim (after KeepVersions was raised)
        var userIds = await db.Users
                              .Where(u => u.HistoryFloor > 0 || db.NoteVersions.Count(v => v.UserId == u.Id) > keep)
                              .Select(u => u.Id)
                              .ToListAsync(cancellationToken);

        var trimmed = 0;
        foreach (var userId in userIds)
        {
            // Immediate transaction, so a pull sees the versions and the floor change together
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // 0 when the user has fewer versions
            var oldestKept = await db.NoteVersions
                                     .Where(v => v.UserId == userId)
                                     .OrderByDescending(v => v.Id)
                                     .Skip(keep - 1)
                                     .Select(v => v.Id)
                                     .FirstOrDefaultAsync(cancellationToken);

            var floor = Math.Max(oldestKept, await db.Users.Where(u => u.Id == userId).Select(u => u.HistoryFloor).FirstOrDefaultAsync(cancellationToken));

            // The client's versionsToDrop is the same rule. A delete is the note's latest version only while the note is deleted
            trimmed += await db.NoteVersions
                               .Where(v => v.UserId == userId
                                        && v.Id < floor
                                        && (db.NoteVersions.Any(o => o.NoteId == v.NoteId && o.Id > v.Id && o.Id < floor)
                                         || v.Kind == NoteVersionKind.Deleted && !db.NoteVersions.Any(o => o.NoteId == v.NoteId && o.Id > v.Id)))
                               .ExecuteDeleteAsync(cancellationToken);

            await db.Users
                    .Where(u => u.Id == userId && u.HistoryFloor < floor)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.HistoryFloor, floor), cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        activity?.SetTag("trimmed", trimmed);
        logger.LogInformation("Trimmed {Count} note versions, keeping {Keep} per user.", trimmed, keep);
    }
    #endregion
}