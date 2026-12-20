using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Services;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class HistoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     No merging, so every applied content change is a version of its own.
    /// </summary>
    private static readonly Dictionary<string, string> NoMerging = new() { ["History:MergeWithinMinutes"] = "0" };

    [Fact]
    public async Task Backfill_ImportsLiveNotesWithoutVersions()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             live    = Guid.CreateVersion7();
        var             deleted = Guid.CreateVersion7();
        var             entry   = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Checklist(live, [Changes.Item(entry, "Milk")]), Changes.Note(deleted)]);
        await client.Push(notes: [Changes.Note(deleted, 1, deleted: true)]);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotesDbContext>();
            await db.NoteVersions.ExecuteDeleteAsync(Ct);
            Assert.Equal(1, await HistoryBackfill.RunAsync(db, Ct));
            Assert.Equal(0, await HistoryBackfill.RunAsync(db, Ct));
        }

        var version = Assert.Single((await client.PullHistory()).Versions);
        Assert.Equal((live, NoteVersionKind.Imported, 1L), (version.NoteId, version.Kind, version.Revision));
        Assert.Null(version.SessionId);
        Assert.Equal("Milk", version.Items![0].Text);
    }

    [Fact]
    public async Task ConflictsAndRejects_RecordNothing()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id)]);

        var result = await client.Push(notes: [Changes.Note(id, 0, text: "stale"), Changes.Note(Guid.CreateVersion7(), sortKey: "!")]);

        Assert.Equal([SyncResultStatus.Conflict, SyncResultStatus.Rejected], result.Notes.Select(r => r.Status));
        Assert.Single((await client.PullHistory()).Versions);
    }

    [Fact]
    public async Task Create_RecordsAVersionWithTheDevice()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        var (me, _) = await client.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.App, "Pixel 7 Pro");

        await client.Push(notes: [Changes.Note(id, title: "Recipe", text: "Flour", sortKey: "b", pinned: true)]);

        var history = await client.PullHistory();
        var version = Assert.Single(history.Versions);
        Assert.True(history.Full);
        Assert.False(history.More);
        Assert.Equal(1, history.Cursor);
        Assert.Equal(SyncService.DefaultMergeWithinMinutes, history.MergeWithinMinutes);
        Assert.Equal(id, version.NoteId);
        Assert.Equal(NoteVersionKind.Created, version.Kind);
        Assert.Equal(1, version.Revision);
        Assert.Equal(me.SessionId, version.SessionId);
        Assert.Equal(SessionKind.App, version.SessionKind);
        Assert.Equal("Pixel 7 Pro", version.DeviceName);
        Assert.Equal(("Recipe", "Flour", "b", true), (version.Title, version.Text, version.SortKey, version.Pinned));
        Assert.Null(version.Items);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, version.CreatedAt);
    }

    [Fact]
    public async Task Delete_KeepsTheContent_AndBringingItBackIsRestored()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        var             entry   = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(entry, "Milk", true)], title: "Shopping", sortKey: "c", pinned: true)]);

        // Within the merge window, but a delete is always a version of its own
        await client.Push(notes: [Changes.Note(id, 1, deleted: true)]);
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(entry, "Milk")], 2, "Shopping")]);

        var versions = (await client.PullHistory()).Versions;
        Assert.Equal([NoteVersionKind.Created, NoteVersionKind.Deleted, NoteVersionKind.Restored], versions.Select(v => v.Kind));

        var deleted = versions[1];
        Assert.Equal(2, deleted.Revision);
        Assert.Equal(("Shopping", NoteType.Checklist, "c", true), (deleted.Title, deleted.Type, deleted.SortKey, deleted.Pinned));
        var item = Assert.Single(deleted.Items!);
        Assert.Equal((entry, "Milk", true), (item.Id, item.Text, item.Checked));
        Assert.False(versions[2].Items![0].Checked);
    }

    [Fact]
    public async Task DeletedNote_KeepsItsHistory_WhateverItsAge()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id, title: "Recipe", text: "Flour")]);
        await client.Push(notes: [Changes.Note(id, 1, deleted: true)]);

        // Far past Maintenance:KeepDeletedForDays and the web session's lifetime
        factory.Clock.Advance(TimeSpan.FromDays(1000));
        await client.LoginAsAdmin();
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        Assert.Equal([NoteVersionKind.Created, NoteVersionKind.Deleted], (await client.PullHistory()).Versions.Select(v => v.Kind));

        // The tombstone stayed too, so a device that never saw the delete still gets it, and bringing the note back is a restore
        var pull = await client.Pull(1);
        Assert.False(pull.Full);
        Assert.True(Assert.Single(pull.Notes).Deleted);

        var result = await client.Push(notes: [Changes.Note(id, 2, "Recipe", "Flour")]);
        Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
        Assert.Equal(NoteVersionKind.Restored, (await client.PullHistory()).Versions[^1].Kind);
    }

    [Fact]
    public async Task Edits_OfAnotherSession_AddAVersion()
    {
        await using var factory = new NotesApiFactory();
        var             pc      = factory.CreateApiClient();
        var             phone   = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await pc.LoginAsAdmin();
        await phone.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.App, "Phone");

        await pc.Push(notes: [Changes.Note(id, text: "pc")]);
        await phone.Push(notes: [Changes.Note(id, 1, text: "phone")]);
        await pc.Push(notes: [Changes.Note(id, 2, text: "pc again")]);

        var versions = (await pc.PullHistory()).Versions;
        Assert.Equal(["pc", "phone", "pc again"], versions.Select(v => v.Text));
        Assert.Equal([null, "Phone", null], versions.Select(v => v.DeviceName));
    }

    [Fact]
    public async Task Edits_OfOneSessionWithinTheWindow_UpdateItsVersion()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id, text: "1")]);
        var created = factory.Clock.GetUtcNow().UtcDateTime;

        factory.Clock.Advance(TimeSpan.FromMinutes(9));
        await client.Push(notes: [Changes.Note(id, 1, text: "2")]);
        factory.Clock.Advance(TimeSpan.FromMinutes(9));
        await client.Push(notes: [Changes.Note(id, 2, text: "3")]);

        // The window counts from the version's last edit
        var merged = Assert.Single((await client.PullHistory()).Versions);
        Assert.Equal(NoteVersionKind.Created, merged.Kind);
        Assert.Equal("3", merged.Text);
        Assert.Equal(3, merged.Revision);
        Assert.Equal(created, merged.CreatedAt);
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, merged.UpdatedAt);

        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await client.Push(notes: [Changes.Note(id, 3, text: "4")]);

        var versions = (await client.PullHistory()).Versions;
        Assert.Equal([NoteVersionKind.Created, NoteVersionKind.Edited], versions.Select(v => v.Kind));
        Assert.Equal(["3", "4"], versions.Select(v => v.Text));

        // Incremental pulls see the merged version again under its new revision
        var since = (await client.PullHistory(3)).Versions;
        Assert.Equal(["4"], since.Select(v => v.Text));
    }

    [Fact]
    public async Task History_IsPerUser()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             other   = factory.CreateApiClient();
        var             mine    = Guid.CreateVersion7();
        var             theirs  = Guid.CreateVersion7();
        await admin.LoginAsAdmin();
        await admin.CreateUser("other", "password1");
        await other.Login("other", "password1");

        await admin.Push(notes: [Changes.Note(mine)]);
        await other.Push(notes: [Changes.Note(theirs)]);

        Assert.Equal([mine], (await admin.PullHistory()).Versions.Select(v => v.NoteId));
        Assert.Equal([theirs], (await other.PullHistory()).Versions.Select(v => v.NoteId));
    }

    [Fact]
    public async Task PlacementOnly_MakesNoVersion()
    {
        await using var factory = new NotesApiFactory(settings: NoMerging);
        var             client  = factory.CreateApiClient();
        var             groupId = Guid.CreateVersion7();
        var             id      = Guid.CreateVersion7();
        var             parent  = Guid.CreateVersion7();
        var             child   = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(groupId, "Group")], [Changes.Checklist(id, [Changes.Item(parent, "Parent", children: Changes.Item(child, "Child"))])]);

        // Group, order, pin and collapsing
        var result = await client.Push(notes:
        [
            new
            {
                id,
                baseRevision = 1,
                deleted      = false,
                groupId,
                type    = NoteType.Checklist,
                title   = "List",
                text    = (string?) null,
                items   = new[] { Changes.Item(parent, "Parent", collapsed: true, children: Changes.Item(child, "Child")) },
                sortKey = "z",
                pinned  = true
            }
        ]);

        Assert.Equal(SyncResultStatus.Applied, result.Notes[0].Status);
        Assert.Equal(2, result.Notes[0].Note!.Revision);
        Assert.Equal(1, Assert.Single((await client.PullHistory()).Versions).Revision);

        // Ticking is content
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(parent, "Parent", true, children: Changes.Item(child, "Child", true))], 2)]);
        var versions = (await client.PullHistory()).Versions;
        Assert.Equal(2, versions.Length);
        Assert.True(versions[1].Items![0].Children[0].Checked);
    }

    [Fact]
    public async Task Pull_NegativeCursor_Returns400()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();

        var response = await client.Get("/api/History?since=-1");

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
    }

    [Fact]
    public async Task Pull_PagesNeverSplitARevision()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.Push(notes: [.. Enumerable.Range(0, 120).Select(_ => Changes.Note(Guid.CreateVersion7()))]);
        await client.Push(notes: [.. Enumerable.Range(0, 120).Select(_ => Changes.Note(Guid.CreateVersion7()))]);
        await client.Push(notes: [Changes.Note(Guid.CreateVersion7())]);

        var first = await client.PullHistory();
        Assert.True(first.Full);
        Assert.True(first.More);
        Assert.Equal(1, first.Cursor);
        Assert.Equal(120, first.Versions.Length);

        var second = await client.PullHistory(first.Cursor);
        Assert.False(second.Full);
        Assert.False(second.More);
        Assert.Equal(3, second.Cursor);
        Assert.Equal(121, second.Versions.Length);
        Assert.Equal([2, 3], second.Versions.Select(v => v.Revision).Distinct());

        // A cursor ahead of the server (a restored database) starts over
        var restored = await client.PullHistory(99);
        Assert.True(restored.Full);
        Assert.Equal(1, restored.Versions[0].Revision);
    }

    [Fact]
    public async Task RevokedSession_KeepsTheDeviceName()
    {
        await using var factory = new NotesApiFactory();
        var             phone   = factory.CreateApiClient();
        var             pc      = factory.CreateApiClient();
        await phone.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.App, "Phone");
        await pc.LoginAsAdmin();
        await phone.Push(notes: [Changes.Note(Guid.CreateVersion7())]);

        await phone.PostJson("/api/Auth/Logout");

        var version = Assert.Single((await pc.PullHistory()).Versions);
        Assert.Null(version.SessionId);
        Assert.Equal("Phone", version.DeviceName);
    }

    [Fact]
    public async Task Trim_HoldsTheFloor_AfterKeepVersionsWasRaised()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>(NoMerging) { ["History:KeepVersions"] = "10" });
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id, text: "1")]);
        await client.Push(notes: [Changes.Note(id, 1, text: "2")]);
        await client.Push(notes: [Changes.Note(id, 2, text: "3")]);
        await client.Push(notes: [Changes.Note(id, 3, text: "4")]);
        var floor = (await client.PullHistory()).Versions[2].Id;

        // As a trim with a lower count left it. The clients dropped the first version when the third one came
        await using (var db = factory.CreateDbContext())
        {
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.HistoryFloor, floor), Ct);
        }

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        var history = await client.PullHistory();
        Assert.Equal(floor, history.Floor);
        Assert.Equal(["2", "3", "4"], history.Versions.Select(v => v.Text));
    }

    [Fact]
    public async Task Trim_KeepsTheNewestAndOneOlderVersionOfEachNote()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>(NoMerging) { ["History:KeepVersions"] = "3" });
        var             client  = factory.CreateApiClient();
        var             a       = Guid.CreateVersion7();
        var             b       = Guid.CreateVersion7();
        var             c       = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(c, text: "c")]);
        await client.Push(notes: [Changes.Note(a, text: "a1")]);
        await client.Push(notes: [Changes.Note(a, 2, text: "a2")]);
        await client.Push(notes: [Changes.Note(b, text: "b")]);
        await client.Push(notes: [Changes.Note(a, 3, text: "a3")]);
        await client.Push(notes: [Changes.Note(a, 5, text: "a4")]);
        var ids = (await client.PullHistory()).Versions.Select(v => v.Id).ToList();

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        // c and a2 are older than the floor, but the newest of their notes there
        var history = await client.PullHistory();
        Assert.Equal(ids[3], history.Floor);
        Assert.Equal(["c", "a2", "b", "a3", "a4"], history.Versions.Select(v => v.Text));

        // Nothing more to trim
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal(5, (await client.PullHistory()).Versions.Length);
    }

    [Fact]
    public async Task Trim_KeepsTheVersionANotesNextEditIsComparedWith()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>(NoMerging) { ["History:KeepVersions"] = "2" });
        var             client  = factory.CreateApiClient();
        var             old     = Guid.CreateVersion7();
        var             other   = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(old, text: "old1")]);
        await client.Push(notes: [Changes.Note(old, 1, text: "old2")]);
        await client.Push(notes: [Changes.Note(other, text: "a")]);
        await client.Push(notes: [Changes.Note(other, 3, text: "b")]);
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal(["old2", "a", "b"], (await client.PullHistory()).Versions.Select(v => v.Text));

        // The old version isn't the note's latest any more, but the only one to compare the edit with
        await client.Push(notes: [Changes.Note(old, 2, text: "old3")]);
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal(["old2", "a", "b", "old3"], (await client.PullHistory()).Versions.Select(v => v.Text));

        // Once the edit is old too, it takes over
        await client.Push(notes: [Changes.Note(other, 4, text: "c")]);
        await client.Push(notes: [Changes.Note(other, 6, text: "d")]);
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal(["b", "old3", "c", "d"], (await client.PullHistory()).Versions.Select(v => v.Text));
    }

    [Fact]
    public async Task Trim_RemovesADeletedNotesHistory_AndThenItsOldTombstone()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string>(NoMerging) { ["History:KeepVersions"] = "2" });
        var             client  = factory.CreateApiClient();
        var             deleted = Guid.CreateVersion7();
        var             edited  = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(deleted, text: "gone")]);
        await client.Push(notes: [Changes.Note(deleted, 1, deleted: true)]);
        await client.Push(notes: [Changes.Note(edited, text: "1")]);

        // The delete is one of the two newest versions, so the one before it stays too
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal([NoteVersionKind.Created, NoteVersionKind.Deleted, NoteVersionKind.Created], (await client.PullHistory()).Versions.Select(v => v.Kind));

        // Two newer ones push the note's whole history out, although the delete is its latest version
        await client.Push(notes: [Changes.Note(edited, 3, text: "2")]);
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal(["1", "2"], (await client.PullHistory()).Versions.Select(v => v.Text));

        // The tombstone is still too young to purge
        Assert.True(Assert.Single((await client.Pull(1)).Notes, n => n.Id == deleted).Deleted);

        factory.Clock.Advance(TimeSpan.FromDays(91));
        await client.LoginAsAdmin();
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        var pull = await client.Pull(1);
        Assert.True(pull.Full);
        Assert.Equal([edited], pull.Notes.Select(n => n.Id));
    }
}