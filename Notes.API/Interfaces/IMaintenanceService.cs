namespace Notes.API.Interfaces;

/// <summary>
///     Periodic cleanup, run every <c>Maintenance:IntervalInMinutes</c> unless <c>Maintenance:Disable</c> is set.
/// </summary>
public interface IMaintenanceService : IHostedService
{
    /// <summary>
    ///     Runs every maintenance job now and records the run, outside the regular schedule.
    /// </summary>
    Task Run(CancellationToken cancellationToken);
}