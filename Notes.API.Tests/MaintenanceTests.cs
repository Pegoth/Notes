using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Tests.Infrastructure;
using Notes.Persistence.Constants;

namespace Notes.API.Tests;

public class MaintenanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Run_DeletesExpiredSessionsOnly()
    {
        await using var factory = new NotesApiFactory();
        var (expired, _) = await factory.CreateApiClient().LoginAsAdmin();

        factory.Clock.Advance(TimeSpan.FromDays(31));
        var (current, _) = await factory.CreateApiClient().LoginAsAdmin();

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        await using var db = factory.CreateDbContext();
        Assert.Equal([current.SessionId], db.Sessions.Select(s => s.Id).ToList());
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, await db.GetStateValue<DateTime?>(StateKeys.LastMaintenance, null, Ct));
        Assert.NotEqual(expired.SessionId, current.SessionId);
    }
}