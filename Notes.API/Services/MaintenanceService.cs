using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.Persistence;
using Notes.Persistence.Constants;
using Notes.Persistence.Models;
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
    ISyncNotifier                      notifier,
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
        await DeleteOldNotices(db, cancellationToken);
        await DeleteExpiredShares(db, cancellationToken);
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
    ///     Deletes notices of new logins when the device's cookie ends too: without its notice the device would count as the user's own. Others go after
    ///     <c>Maintenance:KeepDeletedForDays</c>, except open invitations, which last as long as their sender wanted.
    /// </summary>
    private async Task DeleteOldNotices(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.delete_old_notices");

        var now         = time.GetUtcNow().UtcDateTime;
        var loginCutoff = now - KnownDeviceService.Lifetime;
        var cutoff      = now - TimeSpan.FromDays(config.CurrentValue.KeepDeletedForDays ?? DefaultKeepDeletedForDays);
        var deleted = await db.Notices
                              .Where(n => n.Kind != NoticeKind.ShareInvited
                                       && n.UpdatedAt
                                        < (n.Kind == NoticeKind.NewLogin
                                               ? loginCutoff
                                               : cutoff))
                              .ExecuteDeleteAsync(cancellationToken);

        activity?.SetTag("deleted", deleted);
        logger.LogInformation("Deleted {Count} old notices.", deleted);
    }

    /// <summary>
    ///     Deletes invitations and links whose own time is over. They stopped working then, so this only cleans up, and tells the devices of both sides.
    /// </summary>
    private async Task DeleteExpiredShares(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.delete_expired_shares");

        var now = time.GetUtcNow().UtcDateTime;

        // Immediate transaction, so nobody gives one more time meanwhile
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var shares = await db.Shares
                             .AsTracking()
                             .Include(s => s.Note)
                             .Include(s => s.Owner)
                             .Include(s => s.Recipient)
                             .Where(s => s.ExpiresAt <= now)
                             .ToListAsync(cancellationToken);

        var links = await db.ShareLinks
                            .AsTracking()
                            .Include(l => l.Note!)
                            .ThenInclude(n => n.User)
                            .Where(l => l.ExpiresAt <= now)
                            .ToListAsync(cancellationToken);

        // The owner's note no longer counts as shared, and the recipient's notice goes with the invitation
        var owners = shares.Select(s => s.Owner).Concat(links.Select(l => l.Note!.User)).OfType<UserDbo>().ToHashSet();
        var users  = shares.Select(s => s.Recipient).OfType<UserDbo>().Concat(owners).ToHashSet();
        foreach (var user in users)
            user.SyncRevision++;

        foreach (var note in shares.Select(s => s.Note).Concat(links.Select(l => l.Note)).OfType<NoteDbo>().Distinct())
            note.Revision = owners.Single(u => u.Id == note.UserId).SyncRevision;

        db.Shares.RemoveRange(shares);
        db.ShareLinks.RemoveRange(links);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        foreach (var user in users)
            notifier.Notify(user.Id);

        activity?.SetTag("shares", shares.Count);
        activity?.SetTag("links", links.Count);
        logger.LogInformation("Deleted {ShareCount} invitations and {LinkCount} links whose time was over.", shares.Count, links.Count);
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
    ///     Deletes group, note and dashboard tombstones older than <c>Maintenance:KeepDeletedForDays</c>, except groups and notes that a version still has: they can be
    ///     restored until <see cref="TrimHistory" /> removes the last one. Raises the user's <c>PurgedRevision</c> to the highest purged revision, so clients with
    ///     an older cursor do a full sync instead of missing the deletes. The dashboard items of purged notes and group pages go with them; that changes no revision,
    ///     because clients ignore items of notes they don't have.
    /// </summary>
    private async Task PurgeTombstones(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.purge_tombstones");

        var keepFor = TimeSpan.FromDays(config.CurrentValue.KeepDeletedForDays ?? DefaultKeepDeletedForDays);
        var cutoff  = time.GetUtcNow().UtcDateTime - keepFor;

        var userIds = await db.Users
                              .Where(u => u.Groups.Any(g => g.DeletedAt < cutoff && !db.VersionGroups.Any(c => c.GroupId == g.Id))
                                       || u.Notes.Any(n => n.DeletedAt < cutoff && !db.VersionNotes.Any(c => c.NoteId == n.Id))
                                       || u.Dashboards.Any(d => d.DeletedAt < cutoff))
                              .Select(u => u.Id)
                              .ToListAsync(cancellationToken);

        var purged = 0;
        foreach (var userId in userIds)
        {
            // Immediate transaction, so a push sees the tombstones and PurgedRevision change together
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var groups     = db.Groups.Where(g => g.UserId == userId && g.DeletedAt < cutoff && !db.VersionGroups.Any(c => c.GroupId == g.Id));
            var notes      = db.Notes.Where(n => n.UserId == userId && n.DeletedAt < cutoff && !db.VersionNotes.Any(c => c.NoteId == n.Id));
            var dashboards = db.Dashboards.Where(d => d.UserId == userId && d.DeletedAt < cutoff);
            var highest = new[]
            {
                await groups.MaxAsync(g => (long?) g.Revision, cancellationToken) ?? 0, await notes.MaxAsync(n => (long?) n.Revision, cancellationToken) ?? 0, await dashboards.MaxAsync(d => (long?) d.Revision, cancellationToken) ?? 0
            }.Max();

            await db.Users
                    .Where(u => u.Id == userId && u.PurgedRevision < highest)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.PurgedRevision, highest), cancellationToken);

            await db.DashboardItems
                    .Where(i => i.Dashboard!.UserId == userId && (notes.Any(n => n.Id == i.NoteId) || groups.Any(g => g.Id == i.Page)))
                    .ExecuteDeleteAsync(cancellationToken);

            purged += await notes.ExecuteDeleteAsync(cancellationToken);
            purged += await groups.ExecuteDeleteAsync(cancellationToken);
            purged += await dashboards.ExecuteDeleteAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        activity?.SetTag("purged", purged);
        logger.LogInformation("Purged {Count} tombstones older than {Cutoff}.", purged, cutoff);
    }

    /// <summary>
    ///     Keeps each user's newest <c>History:KeepVersions</c> versions and deletes the older ones, whatever their age and size. Versions with nothing left to show don't
    ///     count. Raises the user's <c>HistoryFloor</c> to the oldest version kept, which tells the clients to delete theirs too.
    /// </summary>
    private async Task TrimHistory(NotesDbContext db, CancellationToken cancellationToken)
    {
        using var activity = Telemetry.StartActivity("maintenance.trim_history");

        var keep = historyConfig.CurrentValue.KeepVersions ?? DefaultKeepVersions;
        if (keep == HistoryConfig.KeepAll)
            return;

        var userIds = await db.Users
                              .Where(u => db.Versions.Count(v => v.UserId == u.Id && (v.NoteCount > 0 || v.GroupCount > 0)) > keep)
                              .Select(u => u.Id)
                              .ToListAsync(cancellationToken);

        var trimmed = 0;
        foreach (var userId in userIds)
        {
            // Immediate transaction, so a pull sees the versions and the floor change together
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // Nothing removes versions in between but this, so there are still more than that
            var floor = await db.Versions
                                .Where(v => v.UserId == userId && (v.NoteCount > 0 || v.GroupCount > 0))
                                .OrderByDescending(v => v.Id)
                                .Skip(keep - 1)
                                .Select(v => v.Id)
                                .FirstOrDefaultAsync(cancellationToken);

            trimmed += await db.Versions.Where(v => v.UserId == userId && v.Id < floor).ExecuteDeleteAsync(cancellationToken);
            await db.Users
                    .Where(u => u.Id == userId && u.HistoryFloor < floor)
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.HistoryFloor, floor), cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        activity?.SetTag("trimmed", trimmed);
        logger.LogInformation("Trimmed {Count} versions, keeping {Keep} per user.", trimmed, keep);
    }
    #endregion
}