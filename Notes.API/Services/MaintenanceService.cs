using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notes.API.Diagnostics;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.Persistence;
using Notes.Persistence.Constants;

namespace Notes.API.Services;

public class MaintenanceService
(
    ILogger<MaintenanceService>        logger,
    IOptionsMonitor<MaintenanceConfig> config,
    IDbContextFactory<NotesDbContext>  dbFactory,
    TimeProvider                       time
) : BackgroundService, IMaintenanceService
{
    public const int DefaultIntervalInMinutes  = 60;
    public const int DefaultKeepDeletedForDays = 90;

    private static readonly TimeSpan ErrorDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
            try
            {
                // Any config change ends the wait, so a new interval or Disable applies at once
                using var configChanged = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                using var registration  = config.OnChange(_ => configChanged.Cancel());

                var delay = await GetDelay(stoppingToken);
                if (delay <= TimeSpan.Zero)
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
    #endregion
}