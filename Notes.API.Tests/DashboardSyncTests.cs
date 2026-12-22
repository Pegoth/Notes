using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

public class DashboardSyncTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<object> InvalidDashboards()
    {
        var note = Guid.CreateVersion7();
        return
        [
            Changes.Dashboard(Guid.Empty),
            Changes.Dashboard(Guid.CreateVersion7(), " "),
            Changes.Dashboard(Guid.CreateVersion7(), new('a', 101)),
            Changes.Dashboard(Guid.CreateVersion7(), sortKey: "a-b"),
            Changes.Dashboard(Guid.CreateVersion7(), columns: 0),
            Changes.Dashboard(Guid.CreateVersion7(), columns: 13),
            Changes.Dashboard(Guid.CreateVersion7(), rows: 0),
            Changes.Dashboard(Guid.CreateVersion7(), rows: 13),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, 3, width: 2)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, int.MaxValue)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, 1, width: int.MaxValue)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, -1)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, width: 0)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, y: -1)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, y: 100_001)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, height: 101)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(Guid.Empty)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note, page: Guid.Empty)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [Changes.Tile(note), Changes.Tile(note, 1)]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [null!]),
            Changes.Dashboard(Guid.CreateVersion7(), items: [.. Enumerable.Range(0, 10_001).Select(_ => Changes.Tile(Guid.CreateVersion7()))])
        ];
    }

    [Theory]
    [MemberData(nameof(InvalidDashboards))]
    public async Task Push_InvalidDashboard_IsRejected(object change)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.Push(dashboards: [change]);

        Assert.Equal(SyncResultStatus.Rejected, response.Dashboards[0].Status);
        Assert.Equal(ErrorCodes.Invalid, response.Dashboards[0].Error);
        Assert.Equal(0, (await client.Pull(0)).Cursor);
    }

    [Theory]
    [InlineData("""{"groups": [], "notes": []}""")]
    [InlineData("""{"groups": [], "notes": [], "dashboards": null}""")]
    [InlineData("""{"groups": [], "notes": [], "dashboards": [null]}""")]

    // An item without inDrawer, as a page of protocol 4 sends it
    [InlineData(
        """{"groups": [], "notes": [], "dashboards": [{"id": "0193e8a0-0000-7000-8000-000000000001", "deleted": false, "name": "Desk", "sortKey": "a", "columns": 4, "rows": 3, "items": [{"page": null, "noteId": "0193e8a0-0000-7000-8000-000000000002", "x": 0, "y": 0, "width": 1, "height": 1}]}]}""")]
    public async Task Push_MalformedDashboards_Returns400(string json)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PushJson(json);

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Maintenance_PurgesOldDashboardTombstones_AndItemsOfPurgedNotes()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var kept      = Guid.CreateVersion7();
        var purged    = Guid.CreateVersion7();
        var dashboard = Guid.CreateVersion7();
        var old       = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(kept), Changes.Note(purged)],
                          dashboards: [Changes.Dashboard(dashboard, items: [Changes.Tile(kept), Changes.Tile(purged, 1)]), Changes.Dashboard(old, "Old")]);

        await client.Push(notes: [Changes.Note(purged, 1, deleted: true)], dashboards: [Changes.Dashboard(old, "", 1, true)]);

        // Past the 90 days of Maintenance:KeepDeletedForDays, and the web session's lifetime
        factory.Clock.Advance(TimeSpan.FromDays(91));
        await client.LoginAsAdmin();
        await using (var db = factory.CreateDbContext())
        {
            // What a version still has isn't purged (HistoryTests)
            await db.Versions.ExecuteDeleteAsync(Ct);
        }

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal([dashboard], await db.Dashboards.Select(d => d.Id).ToListAsync(Ct));
            Assert.Equal([kept], await db.DashboardItems.Select(i => i.NoteId).ToListAsync(Ct));
            Assert.Equal(2, (await db.Users.SingleAsync(Ct)).PurgedRevision);
        }

        Assert.True((await client.Pull(1)).Full);
    }

    [Fact]
    public async Task Push_AnotherUsersDashboard_IsRejectedWithoutRevealingIt()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             bob     = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("bob", "bob-password");
        await bob.Login("bob", "bob-password");
        var dashboardId = Guid.CreateVersion7();
        await admin.Push(dashboards: [Changes.Dashboard(dashboardId, "Admin's")]);

        var response = await bob.Push(dashboards: [Changes.Dashboard(dashboardId, "Bob's", 1)]);

        Assert.Equal(SyncResultStatus.Rejected, response.Dashboards[0].Status);
        Assert.Equal(ErrorCodes.IdConflict, response.Dashboards[0].Error);
        Assert.Null(response.Dashboards[0].Dashboard);
        Assert.Empty((await bob.Pull(0)).Dashboards);
    }

    [Fact]
    public async Task Push_CreatesUpdatesAndPullsDashboards()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var groupId     = Guid.CreateVersion7();
        var noteId      = Guid.CreateVersion7();
        var dashboardId = Guid.CreateVersion7();

        // The note and the group come in the same push, before the dashboard
        var created = await client.Push([Changes.Group(groupId, "Work")],
                                        [Changes.Note(noteId, groupId: groupId)],
                                        [Changes.Dashboard(dashboardId, items: [Changes.Tile(noteId, 1, 2, 2), Changes.Tile(noteId, page: groupId)])]);

        var result = created.Dashboards.Single();
        Assert.Equal(SyncResultStatus.Applied, result.Status);
        Assert.Equal(1, result.Dashboard!.Revision);
        Assert.Equal((4, 3), (result.Dashboard.Columns, result.Dashboard.Rows));
        Assert.Equal(2, result.Dashboard.Items.Count);
        var home = result.Dashboard.Items.Single(i => i.Page is null);
        Assert.Equal((1, 2, 2, 1), (home.X, home.Y, home.Width, home.Height));
        Assert.Equal(groupId, result.Dashboard.Items.Single(i => i.Page is not null).Page);

        var updated = await client.Push(dashboards:
        [
            Changes.Dashboard(dashboardId,
                              "Laptop",
                              1,
                              columns: 6,
                              rows: 4,
                              items: [Changes.Tile(noteId, 3, 0, 3, 2)])
        ]);

        Assert.Equal(SyncResultStatus.Applied, updated.Dashboards[0].Status);
        Assert.Equal(2, updated.Dashboards[0].Dashboard!.Revision);

        var pulled = (await client.Pull(1)).Dashboards.Single();
        Assert.Equal("Laptop", pulled.Name);
        Assert.Equal((6, 4), (pulled.Columns, pulled.Rows));
        var item = pulled.Items.Single();
        Assert.Equal((null, noteId, 3, 0, 3, 2), (item.Page, item.NoteId, item.X, item.Y, item.Width, item.Height));

        await using var db = factory.CreateDbContext();
        Assert.Equal(1, await db.DashboardItems.CountAsync(Ct));
    }

    [Fact]
    public async Task Push_DashboardChangesCountTowardsTheLimit()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.PushRaw(notes: [.. Enumerable.Range(0, 150).Select(_ => Changes.Note(Guid.CreateVersion7()))],
                                            dashboards: [.. Enumerable.Range(0, 51).Select(_ => Changes.Dashboard(Guid.CreateVersion7()))]);

        await response.AssertError(HttpStatusCode.RequestEntityTooLarge, ErrorCodes.TooManyChanges);
    }

    [Fact]
    public async Task Push_DashboardsRecordNoHistory()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var dashboardId = Guid.CreateVersion7();

        await client.Push(dashboards: [Changes.Dashboard(dashboardId)]);
        await client.Push(dashboards: [Changes.Dashboard(dashboardId, "", 1, true)]);

        Assert.Empty((await client.PullHistory()).Versions);
    }

    [Fact]
    public async Task Push_Delete_LeavesATombstone_ThatAnEditBringsBack()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId      = Guid.CreateVersion7();
        var dashboardId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId)], dashboards: [Changes.Dashboard(dashboardId, items: [Changes.Tile(noteId)])]);

        var deleted = await client.Push(dashboards: [Changes.Dashboard(dashboardId, "", 1, true)]);
        Assert.True(deleted.Dashboards[0].Dashboard!.Deleted);
        Assert.Equal("", deleted.Dashboards[0].Dashboard!.Name);
        Assert.Empty(deleted.Dashboards[0].Dashboard!.Items);
        Assert.Empty((await client.Pull(0)).Dashboards);
        Assert.True((await client.Pull(1)).Dashboards.Single().Deleted);

        // Deleting it again changes nothing
        var again = await client.Push(dashboards: [Changes.Dashboard(dashboardId, "", 2, true)]);
        Assert.Equal((SyncResultStatus.Applied, 2L), (again.Dashboards[0].Status, again.Dashboards[0].Dashboard!.Revision));

        var restored = await client.Push(dashboards: [Changes.Dashboard(dashboardId, "Back", 2, items: [Changes.Tile(noteId)])]);
        Assert.False(restored.Dashboards[0].Dashboard!.Deleted);
        Assert.Equal("Back", (await client.Pull(0)).Dashboards.Single().Name);

        // A delete of a dashboard the server never had
        var missing = await client.Push(dashboards: [Changes.Dashboard(Guid.CreateVersion7(), "", deleted: true)]);
        Assert.Equal(SyncResultStatus.Applied, missing.Dashboards[0].Status);
        Assert.Null(missing.Dashboards[0].Dashboard);
    }

    [Fact]
    public async Task Push_DrawerItems_AreStoredAndPulled_AndMovingOneIsAChange()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var onGrid      = Guid.CreateVersion7();
        var inDrawer    = Guid.CreateVersion7();
        var dashboardId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(onGrid), Changes.Note(inDrawer)]);

        // In the drawer, y is the place and the size is the last one on the grid
        var created = await client.Push(dashboards:
        [
            Changes.Dashboard(dashboardId,
                              items:
                              [
                                  Changes.Tile(onGrid, 1, 2),
                                  Changes.Tile(inDrawer,
                                               2,
                                               0,
                                               2,
                                               3,
                                               drawer: true)
                              ])
        ]);

        var items = created.Dashboards[0].Dashboard!.Items;
        Assert.False(items.Single(i => i.NoteId == onGrid).InDrawer);
        var drawer = items.Single(i => i.NoteId == inDrawer);
        Assert.Equal((true, 2, 0, 2, 3), (drawer.InDrawer, drawer.X, drawer.Y, drawer.Width, drawer.Height));

        // Only the flag changes
        var moved = await client.Push(dashboards:
        [
            Changes.Dashboard(dashboardId,
                              baseRevision: 2,
                              items:
                              [
                                  Changes.Tile(onGrid, 1, 2, drawer: true),
                                  Changes.Tile(inDrawer,
                                               2,
                                               0,
                                               2,
                                               3,
                                               drawer: true)
                              ])
        ]);

        Assert.Equal(SyncResultStatus.Applied, moved.Dashboards[0].Status);
        Assert.Equal(3, moved.Dashboards[0].Dashboard!.Revision);
        Assert.All((await client.Pull(2)).Dashboards.Single().Items, i => Assert.True(i.InDrawer));
        await using var db = factory.CreateDbContext();
        Assert.Equal(2, await db.DashboardItems.CountAsync(i => i.InDrawer, Ct));
    }

    [Fact]
    public async Task Push_ItemsOfUnknownNotesAndPages_AreDropped_DeletedOnesKept()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             bob     = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("bob", "bob-password");
        await bob.Login("bob", "bob-password");
        var adminNote = Guid.CreateVersion7();
        var adminPage = Guid.CreateVersion7();
        var bobNote   = Guid.CreateVersion7();
        var deleted   = Guid.CreateVersion7();
        await admin.Push([Changes.Group(adminPage, "Admin's")], [Changes.Note(adminNote)]);
        await bob.Push(notes: [Changes.Note(bobNote), Changes.Note(deleted)]);
        await bob.Push(notes: [Changes.Note(deleted, 1, deleted: true)]);

        var response = await bob.Push(dashboards:
        [
            Changes.Dashboard(Guid.CreateVersion7(),
                              items: [Changes.Tile(bobNote), Changes.Tile(deleted, 1), Changes.Tile(adminNote, 2), Changes.Tile(Guid.CreateVersion7(), 3), Changes.Tile(bobNote, page: adminPage)])
        ]);

        Assert.Equal(SyncResultStatus.Applied, response.Dashboards[0].Status);
        Assert.Equal(new[] { bobNote, deleted }.Order(), response.Dashboards[0].Dashboard!.Items.Select(i => i.NoteId).Order());
        Assert.All(response.Dashboards[0].Dashboard!.Items, i => Assert.Null(i.Page));
    }

    [Fact]
    public async Task Push_SameState_IsANoOp_AndAnOutdatedBaseConflicts()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        var noteId      = Guid.CreateVersion7();
        var dashboardId = Guid.CreateVersion7();
        await client.Push(notes: [Changes.Note(noteId)], dashboards: [Changes.Dashboard(dashboardId, items: [Changes.Tile(noteId)])]);

        var same = await client.Push(dashboards: [Changes.Dashboard(dashboardId, baseRevision: 1, items: [Changes.Tile(noteId)])]);
        Assert.Equal(SyncResultStatus.Applied, same.Dashboards[0].Status);
        Assert.Equal(1, same.Dashboards[0].Dashboard!.Revision);
        Assert.Equal(1, (await client.Pull(0)).Cursor);

        await client.Push(dashboards: [Changes.Dashboard(dashboardId, "Moved", 1, items: [Changes.Tile(noteId, 1)])]);
        var outdated = await client.Push(dashboards: [Changes.Dashboard(dashboardId, "Other", 1)]);
        Assert.Equal(SyncResultStatus.Conflict, outdated.Dashboards[0].Status);
        Assert.Equal("Moved", outdated.Dashboards[0].Dashboard!.Name);
        Assert.Equal(1, outdated.Dashboards[0].Dashboard!.Items.Single().X);
    }
}