using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Tests.Infrastructure;
using Notes.Persistence.Constants;

namespace Notes.API.Tests;

public class MaintenanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Disabled_NeverRuns()
    {
        // Development sets Maintenance:Disable
        await using var factory = new NotesApiFactory();
        await factory.CreateApiClient().GetAsync("/api/Info", Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);

        await using var db = factory.CreateDbContext();
        Assert.Null(await db.GetStateValue<DateTime?>(StateKeys.LastMaintenance, null, Ct));
    }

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

    [Fact]
    public async Task Run_PurgesOldTombstones_AndOlderCursorsGetAFullSync()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             groupId = Guid.CreateVersion7();
        var             purged  = Guid.CreateVersion7();
        var             recent  = Guid.CreateVersion7();
        var             kept    = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(groupId, "Old")], [Changes.Note(purged), Changes.Note(recent), Changes.Note(kept)]);
        await client.Push([Changes.Group(groupId, "Old", 1, true)], [Changes.Note(purged, 1, deleted: true)]);

        // Past the 90 days of Maintenance:KeepDeletedForDays, and the web session's lifetime
        factory.Clock.Advance(TimeSpan.FromDays(91));
        await client.LoginAsAdmin();
        await using (var db = factory.CreateDbContext())
        {
            // A note with versions left isn't purged (HistoryTests)
            await db.NoteVersions.Where(v => v.NoteId == purged).ExecuteDeleteAsync(Ct);
        }

        await client.Push(notes: [Changes.Note(recent, 1, deleted: true)]);

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        await using (var db = factory.CreateDbContext())
        {
            Assert.Empty(db.Groups);
            Assert.Equal(new[] { kept, recent }.Order(), db.Notes.Select(n => n.Id).AsEnumerable().Order());
            Assert.Equal(2, db.Users.Single().PurgedRevision);
        }

        // A client that never saw the purged deletes must start over
        var full = await client.Pull(1);
        Assert.True(full.Full);
        Assert.Equal(3, full.Cursor);
        Assert.Empty(full.Groups);
        Assert.Equal([kept], full.Notes.Select(n => n.Id));

        var incremental = await client.Pull(2);
        Assert.False(incremental.Full);
        Assert.Equal([recent], incremental.Notes.Select(n => n.Id));
        Assert.True(incremental.Notes[0].Deleted);
    }
}