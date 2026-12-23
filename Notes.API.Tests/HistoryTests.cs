using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Interfaces;
using Notes.API.Models.Configs;
using Notes.API.Models.Responses.History;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Tests;

public class HistoryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    ///     No merging, so every push is a version of its own.
    /// </summary>
    private static readonly Dictionary<string, string> NoMerging = new() { ["History:MergeWithinMinutes"] = "0" };

    private static Dictionary<string, string> Keep(int versions)
        => new(NoMerging) { ["History:KeepVersions"] = versions.ToString(CultureInfo.InvariantCulture) };

    /// <summary>
    ///     The versions oldest first, each with its changes as "Kind name" or "Kind title", groups first.
    /// </summary>
    private static string[][] Describe(HistoryPullResponse history)
        => history.Versions
                  .OrderBy(v => v.Id)
                  .Select(v => history.Groups
                                      .Where(c => c.VersionId == v.Id)
                                      .Select(c => $"{c.Kind} {(c.After ?? c.Before)!.Name}")
                                      .Concat(history.Notes.Where(c => c.VersionId == v.Id).Select(c => $"{c.Kind} {(c.After ?? c.Before)!.Title}"))
                                      .ToArray())
                  .ToArray();

    /// <summary>
    ///     Adds versions that each edit the note, from revision 2 on.
    /// </summary>
    private static async Task AddVersions(NotesApiFactory factory, Guid noteId, int count)
    {
        await using var db     = factory.CreateDbContext();
        var             userId = await db.Users.Select(u => u.Id).SingleAsync(Ct);
        var             now    = factory.Clock.GetUtcNow().UtcDateTime;
        for (var i = 0; i < count; i++)
            db.Versions.Add(new()
            {
                UserId    = userId,
                Revision  = i + 2,
                CreatedAt = now,
                UpdatedAt = now,
                NoteCount = 1,
                Notes =
                [
                    new()
                    {
                        NoteId   = noteId,
                        Revision = i + 2,
                        Kind     = VersionChangeKind.Edited,
                        Before = new()
                        {
                            Title   = $"N{i + 1}",
                            Text    = "",
                            SortKey = "a"
                        },
                        After = new()
                        {
                            Title   = $"N{i + 2}",
                            SortKey = "a"
                        }
                    }
                ]
            });

        await db.SaveChangesAsync(Ct);
        await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.SyncRevision, count + 1), Ct);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(-1, true)]
    [InlineData(1, true)]
    [InlineData(0, false)]
    [InlineData(-2, false)]
    public void KeepVersions_IsValidated(int? keepVersions, bool valid)
    {
        var config = new HistoryConfig { KeepVersions = keepVersions };
        if (valid)
            config.Validate();
        else
            Assert.Throws<InvalidOperationException>(config.Validate);
    }

    [Fact]
    public async Task Changes_OfOneSessionCloseTogether_AreOneVersion()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             a       = Guid.CreateVersion7();
        var             b       = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(group, "Work")], [Changes.Note(a, title: "A")]);
        var created = factory.Clock.GetUtcNow().UtcDateTime;

        // The window counts from the version's last change, whatever that changed
        factory.Clock.Advance(TimeSpan.FromMinutes(9));
        await client.Push(notes: [Changes.Note(b, title: "B")]);
        factory.Clock.Advance(TimeSpan.FromMinutes(9));
        await client.Push(notes: [Changes.Note(a, 1, "A2", groupId: group)]);

        var history = await client.PullHistory();
        Assert.Equal([["Created Work", "Created A2", "Created B"]], Describe(history));

        var version = history.Versions[0];
        Assert.Equal((3, 2, 1), (version.Revision, version.NoteCount, version.GroupCount));
        Assert.Equal((created, factory.Clock.GetUtcNow().UtcDateTime), (version.CreatedAt, version.UpdatedAt));
        Assert.Equal(group, history.Notes[0].After!.GroupId);

        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await client.Push(notes: [Changes.Note(b, 2, "B2")]);
        Assert.Equal([["Created Work", "Created A2", "Created B"], ["Edited B2"]], Describe(await client.PullHistory()));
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
        var history = await client.PullHistory();
        Assert.Equal(1, Assert.Single(history.Versions).Revision);
        Assert.Single(history.Notes);
    }

    [Fact]
    public async Task Create_RecordsAVersionWithTheDevice()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.App, "Pixel 7 Pro");

        await client.Push(notes: [Changes.Note(id, title: "Recipe", text: "Flour", sortKey: "b", pinned: true)]);

        var history = await client.PullHistory();
        Assert.Equal((true, false, 1L, 0L), (history.Full, history.More, history.Cursor, history.Floor));

        var version = Assert.Single(history.Versions);
        Assert.Equal((1, SessionKind.App, "Pixel 7 Pro"), (version.Revision, version.SessionKind, version.DeviceName));
        Assert.Equal((1, 0), (version.NoteCount, version.GroupCount));
        Assert.Equal(factory.Clock.GetUtcNow().UtcDateTime, version.CreatedAt);

        var change = Assert.Single(history.Notes);
        Assert.Equal((id, version.Id, 1L, VersionChangeKind.Created), (change.NoteId, change.VersionId, change.Revision, change.Kind));
        Assert.Null(change.Before);
        Assert.Equal(("Recipe", "Flour", "b", true), (change.After!.Title, change.After.Text, change.After.SortKey, change.After.Pinned));
        Assert.Null(change.After.Items);
    }

    [Fact]
    public async Task DeletedNotesAndGroups_CanBeRestored_WhateverTheirAge()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(group, "Work")], [Changes.Note(id, title: "Recipe")]);
        await client.Push([Changes.Group(group, "", 1, true)], [Changes.Note(id, 1, deleted: true)]);

        // Far past Maintenance:KeepDeletedForDays and the web session's lifetime
        factory.Clock.Advance(TimeSpan.FromDays(1000));
        await client.LoginAsAdmin();
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        Assert.Equal([["Created Work", "Created Recipe"], ["Deleted Work", "Deleted Recipe"]], Describe(await client.PullHistory()));

        // The tombstones stayed too, so a device that never saw the deletes still gets them, and bringing the two back is a restore
        var pull = await client.Pull(1);
        Assert.False(pull.Full);
        Assert.True(Assert.Single(pull.Groups).Deleted);
        Assert.True(Assert.Single(pull.Notes).Deleted);

        await client.Push([Changes.Group(group, "Work", 2)], [Changes.Note(id, 2, "Recipe", groupId: group)]);
        Assert.Equal(["Restored Work", "Restored Recipe"], Describe(await client.PullHistory())[^1]);
    }

    [Fact]
    public async Task DeletingAndBringingBack_StartNewVersions()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        var             entry   = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(entry, "Milk", true)], title: "Shopping", sortKey: "c", pinned: true)]);

        // All within the merge window
        await client.Push(notes: [Changes.Note(id, 1, deleted: true)]);
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(entry, "Milk")], 2, "Shopping")]);
        await client.Push(notes: [Changes.Checklist(id, [Changes.Item(entry, "Oat milk")], 3, "Shopping")]);

        var history = await client.PullHistory();
        Assert.Equal([["Created Shopping"], ["Deleted Shopping"], ["Restored Shopping"]], Describe(history));

        // The delete keeps what the tombstone loses
        var deleted = history.Notes.Single(c => c.Kind is VersionChangeKind.Deleted);
        Assert.Null(deleted.After);
        Assert.Equal((NoteType.Checklist, "c", true), (deleted.Before!.Type, deleted.Before.SortKey, deleted.Before.Pinned));
        var item = Assert.Single(deleted.Before.Items!);
        Assert.Equal((entry, "Milk", true), (item.Id, item.Text, item.Checked));

        // A note that came back stays restored when it is edited
        var restored = history.Notes.Single(c => c.Kind is VersionChangeKind.Restored);
        Assert.Null(restored.Before);
        Assert.Equal("Oat milk", restored.After!.Items![0].Text);
    }

    [Fact]
    public async Task EditsTakenBack_LeaveTheVersionWithoutThem()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(group, "Work")], [Changes.Note(id, text: "1")]);
        factory.Clock.Advance(TimeSpan.FromMinutes(11));

        await client.Push([Changes.Group(group, "Job", 1)], [Changes.Note(id, 1, text: "2", pinned: true)]);
        var version = (await client.PullHistory()).Versions[0];
        Assert.Equal((1, 1), (version.NoteCount, version.GroupCount));

        // The order isn't part of it
        await client.Push([Changes.Group(group, "Work", 2, sortKey: "c")], [Changes.Note(id, 2, text: "1", sortKey: "b")]);
        var history = await client.PullHistory();
        Assert.Equal(2, history.Versions.Length);
        Assert.Equal((version.Id, 0, 0), (history.Versions[0].Id, history.Versions[0].NoteCount, history.Versions[0].GroupCount));
        Assert.Equal([VersionChangeKind.Created, VersionChangeKind.Unchanged], history.Notes.Select(c => c.Kind));
        Assert.Equal([VersionChangeKind.Created, VersionChangeKind.Unchanged], history.Groups.Select(c => c.Kind));

        await client.Push(notes: [Changes.Note(id, 3, text: "3", sortKey: "b")]);
        history = await client.PullHistory();
        Assert.Equal((version.Id, 1, 0), (history.Versions[0].Id, history.Versions[0].NoteCount, history.Versions[0].GroupCount));
        Assert.Equal(("1", "3"), (history.Notes[^1].Before!.Text, history.Notes[^1].After!.Text));
    }

    [Fact]
    public async Task Edits_KeepTheNoteFromBeforeTheVersion()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id, title: "Old", text: "1")]);
        factory.Clock.Advance(TimeSpan.FromMinutes(11));

        await client.Push(notes: [Changes.Note(id, 1, "Old", "2")]);
        await client.Push(notes: [Changes.Note(id, 2, "New", "3")]);
        await client.Push(notes: [Changes.Note(id, 3, "Newer", "4")]);

        var change = (await client.PullHistory()).Notes[^1];
        Assert.Equal((VersionChangeKind.Edited, 4), (change.Kind, change.Revision));
        Assert.Equal(("Old", "1"), (change.Before!.Title, change.Before.Text));
        Assert.Equal(("Newer", "4"), (change.After!.Title, change.After.Text));
    }

    [Fact]
    public async Task GroupDelete_HoldsTheNotesThatLeftIt()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             other   = Guid.CreateVersion7();
        var             list    = Guid.CreateVersion7();
        var             edited  = Guid.CreateVersion7();
        var             gone    = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(group, "Work"), Changes.Group(other, "Home")],
        [
            Changes.Checklist(list, [Changes.Item(Guid.CreateVersion7(), "Milk")], groupId: group),
            Changes.Note(edited, title: "Edited", groupId: group),
            Changes.Note(gone, title: "Gone", groupId: group),
            Changes.Note(Guid.CreateVersion7(), title: "Elsewhere", groupId: other)
        ]);

        // Within the merge window, but in the version above the notes were created: it couldn't say that they left the group
        await client.Push([Changes.Group(group, "", 1, true)], [Changes.Note(edited, 1, "Edited 2", groupId: group), Changes.Note(gone, 1, deleted: true)]);

        var history = await client.PullHistory();
        var version = history.Versions[0];
        Assert.Equal((2, 2, 3, 1), (history.Versions.Length, version.Revision, version.NoteCount, version.GroupCount));
        Assert.Equal(["Deleted Gone", "Deleted Work", "Edited Edited 2", "Edited List"], Describe(history)[1].Order());

        var changes = history.Notes.Where(c => c.VersionId == version.Id).ToDictionary(c => c.NoteId);
        Assert.All(changes.Values, c => Assert.Equal(group, c.Before!.GroupId));
        Assert.Null(changes[list].After!.GroupId);
        Assert.Null(changes[edited].After!.GroupId);
        Assert.Null(changes[gone].After);

        // The body is there once
        Assert.Equal("Milk", changes[list].Before!.Items![0].Text);
        Assert.Null(changes[list].After!.Items);
    }

    [Fact]
    public async Task Groups_RecordTheirNameAndHiding()
    {
        await using var factory = new NotesApiFactory(settings: NoMerging);
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(id, "Work")]);
        await client.Push([Changes.Group(id, "Job", 1)]);
        await client.Push([Changes.Group(id, "Job", 2, hiddenFromHome: true)]);
        await client.Push([Changes.Group(id, "Job", 3, sortKey: "z", hiddenFromHome: true)]);
        await client.Push([Changes.Group(id, "", 4, true)]);
        await client.Push([Changes.Group(id, "Job", 5)]);

        var history = await client.PullHistory();
        Assert.Equal([["Created Work"], ["Edited Job"], ["Edited Job"], ["Deleted Job"], ["Restored Job"]], Describe(history));
        Assert.All(history.Versions, v => Assert.Equal((0, 1), (v.NoteCount, v.GroupCount)));
        Assert.Equal(("Work", "Job"), (history.Groups[1].Before!.Name, history.Groups[1].After!.Name));
        Assert.Equal((false, true), (history.Groups[2].Before!.HiddenFromHome, history.Groups[2].After!.HiddenFromHome));

        // The delete has the group as it was last, its place included
        var deleted = history.Groups[3];
        Assert.Equal(("Job", true, "z"), (deleted.Before!.Name, deleted.Before.HiddenFromHome, deleted.Before.SortKey));
        Assert.Null(deleted.After);
        Assert.Null(history.Groups[4].Before);
    }

    [Fact]
    public async Task History_IsPerUser()
    {
        await using var factory = new NotesApiFactory();
        var             admin   = factory.CreateApiClient();
        var             other   = factory.CreateApiClient();
        await admin.LoginAsAdmin();
        await admin.CreateUser("other", "password1");
        await other.Login("other", "password1");

        await admin.Push([Changes.Group(Guid.CreateVersion7(), "Mine")], [Changes.Note(Guid.CreateVersion7(), title: "Mine")]);
        await other.Push([Changes.Group(Guid.CreateVersion7(), "Theirs")], [Changes.Note(Guid.CreateVersion7(), title: "Theirs")]);

        Assert.Equal([["Created Mine", "Created Mine"]], Describe(await admin.PullHistory()));
        Assert.Equal([["Created Theirs", "Created Theirs"]], Describe(await other.PullHistory()));
        Assert.Empty((await other.PullOlderHistory(2)).Versions);
    }

    [Fact]
    public async Task Placement_IsRecorded_ButNotTheOrderOrCollapsing()
    {
        await using var factory = new NotesApiFactory(settings: NoMerging);
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             id      = Guid.CreateVersion7();
        var             parent  = Guid.CreateVersion7();
        var             child   = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(group, "Group")], [Changes.Checklist(id, Items())]);

        // Order and collapsing
        var result = await client.Push(notes: [Changes.Checklist(id, Items(collapsed: true), 1, sortKey: "z")]);
        Assert.Equal((SyncResultStatus.Applied, 2), (result.Notes[0].Status, result.Notes[0].Note!.Revision));
        Assert.Equal(1, Assert.Single((await client.PullHistory()).Versions).Revision);

        // Moving, then pinning. Their versions hold the body once
        await client.Push(notes: [Changes.Checklist(id, Items(collapsed: true), 2, sortKey: "z", groupId: group)]);
        await client.Push(notes:
        [
            Changes.Checklist(id,
                              Items(),
                              3,
                              sortKey: "z",
                              pinned: true,
                              groupId: group)
        ]);

        var changes = (await client.PullHistory()).Notes;
        Assert.Equal(3, changes.Length);
        Assert.Equal((null, group), (changes[1].Before!.GroupId, changes[1].After!.GroupId));
        Assert.Equal((false, true), (changes[2].Before!.Pinned, changes[2].After!.Pinned));
        Assert.All(changes[1..], c => Assert.NotNull(c.Before!.Items));
        Assert.All(changes[1..], c => Assert.Null(c.After!.Items));

        // Ticking is content
        await client.Push(notes:
        [
            Changes.Checklist(id,
                              Items(true),
                              4,
                              sortKey: "z",
                              pinned: true,
                              groupId: group)
        ]);

        changes = (await client.PullHistory()).Notes;
        Assert.Equal((false, true), (changes[3].Before!.Items![0].Children[0].Checked, changes[3].After!.Items![0].Children[0].Checked));

        object[] Items(bool isChecked = false, bool collapsed = false)
            => [Changes.Item(parent, "Parent", isChecked, collapsed, Changes.Item(child, "Child", isChecked))];
    }

    [Fact]
    public async Task Pull_AfterACursor_HasOnlyWhatWasWrittenSince()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             a       = Guid.CreateVersion7();
        var             b       = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(a, title: "A"), Changes.Note(b, title: "B")]);
        await client.Push(notes: [Changes.Note(b, 1, "B2")]);

        // The same version with a new change of B. A isn't sent again
        var history = await client.PullHistory(1);
        Assert.Equal((false, false, 2L), (history.Full, history.More, history.Cursor));
        Assert.Equal((2, 2), (history.Versions.Single().Revision, history.Versions.Single().NoteCount));
        Assert.Equal((b, "B2"), (history.Notes.Single().NoteId, history.Notes.Single().After!.Title));

        history = await client.PullHistory(2);
        Assert.Equal(2, history.Cursor);
        Assert.Empty(history.Versions);
        Assert.Empty(history.Notes);
    }

    [Fact]
    public async Task Pull_IsCompressed_UnlikeOtherRequests()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(Guid.CreateVersion7(), text: new('x', 10_000))]);
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, br");

        var history = await client.Get("/api/History?since=0");
        Assert.Equal("br", history.Content.Headers.ContentEncoding.Single());
        Assert.InRange((await history.Content.ReadAsByteArrayAsync(Ct)).Length, 1, 1000);

        Assert.Empty((await client.Get("/api/Sync?since=0")).Content.Headers.ContentEncoding);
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
    public async Task Pull_PagesEndAtTheirSize_ButNeverSplitAVersion()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             ids     = Enumerable.Range(0, 45).Select(_ => Guid.CreateVersion7()).ToArray();
        var             text    = new string('x', 100_000);
        await client.LoginAsAdmin();

        // Two versions of 4.5 million characters each, and a small one
        await client.Push(notes: ids.Select(id => Changes.Note(id, text: text)).ToArray());
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await client.Push(notes: ids.Select(id => Changes.Note(id, 1, text: text, pinned: true)).ToArray());
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await client.Push(notes: [Changes.Note(Guid.CreateVersion7())]);

        var first = await client.PullHistory();
        Assert.Equal((3L, true, 1), (Assert.Single(first.Versions).Id, first.More, first.Notes.Length));

        var second = await client.PullOlderHistory(3);
        Assert.Equal((2L, true, 45), (Assert.Single(second.Versions).Id, second.More, second.Notes.Length));
        Assert.All(second.Notes, c => Assert.Null(c.After!.Text));

        var third = await client.PullOlderHistory(2);
        Assert.Equal((1L, false, 45), (Assert.Single(third.Versions).Id, third.More, third.Notes.Length));
    }

    [Fact]
    public async Task Pull_Pages_FromTheNewestBack_AndFromACursorOn()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id, title: "N1")]);
        await AddVersions(factory, id, 449);

        var first = await client.PullHistory();
        Assert.Equal((true, true, 450L), (first.Full, first.More, first.Cursor));
        Assert.Equal((200, 450L, 251L), (first.Versions.Length, first.Versions[0].Id, first.Versions[^1].Id));
        Assert.Equal((200, 251L, 450L), (first.Notes.Length, first.Notes[0].VersionId, first.Notes[^1].VersionId));

        var second = await client.PullOlderHistory(251);
        Assert.Equal((false, true, null), (second.Full, second.More, second.Cursor));
        Assert.Equal((250L, 51L), (second.Versions[0].Id, second.Versions[^1].Id));

        var third = await client.PullOlderHistory(51);
        Assert.Equal((false, false, null), (third.Full, third.More, third.Cursor));
        Assert.Equal((50L, 1L), (third.Versions[0].Id, third.Versions[^1].Id));

        // Forwards, oldest first
        var next = await client.PullHistory(100);
        Assert.Equal((false, true, 300L), (next.Full, next.More, next.Cursor));
        Assert.Equal((101L, 300L), (next.Versions[0].Id, next.Versions[^1].Id));
        next = await client.PullHistory(300);
        Assert.Equal((false, false, 450L), (next.Full, next.More, next.Cursor));
        Assert.Equal((301L, 450L), (next.Versions[0].Id, next.Versions[^1].Id));

        // A cursor ahead of the server (a restored database) starts over
        var restored = await client.PullHistory(999);
        Assert.Equal((true, 450L), (restored.Full, restored.Versions[0].Id));
    }

    [Fact]
    public async Task RevokedSession_KeepsItsVersionAndDeviceName()
    {
        await using var factory = new NotesApiFactory();
        var             phone   = factory.CreateApiClient();
        var             pc      = factory.CreateApiClient();
        await phone.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.App, "Phone");
        await pc.LoginAsAdmin();
        await phone.Push(notes: [Changes.Note(Guid.CreateVersion7(), title: "A")]);
        await phone.Push(notes: [Changes.Note(Guid.CreateVersion7(), title: "B")]);

        await phone.PostJson("/api/Auth/Logout");

        var history = await pc.PullHistory();
        Assert.Equal([["Created A", "Created B"]], Describe(history));
        Assert.Equal("Phone", history.Versions[0].DeviceName);

        // Nobody continues the version of a session that is gone
        await pc.Push(notes: [Changes.Note(Guid.CreateVersion7(), title: "C")]);
        Assert.Equal([["Created A", "Created B"], ["Created C"]], Describe(await pc.PullHistory()));
    }

    [Fact]
    public async Task Sessions_TakingTurns_MakeVersionsInTurn()
    {
        await using var factory = new NotesApiFactory();
        var             pc      = factory.CreateApiClient();
        var             phone   = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await pc.LoginAsAdmin();
        await phone.Login(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword, SessionKind.App, "Phone");

        // The notice of the phone's login was the first revision
        await pc.Push(notes: [Changes.Note(id, title: "pc")]);
        await phone.Push(notes: [Changes.Note(id, 2, "phone")]);
        await pc.Push(notes: [Changes.Note(id, 3, "pc again")]);

        var history = await pc.PullHistory();
        Assert.Equal([["Created pc"], ["Edited phone"], ["Edited pc again"]], Describe(history));
        Assert.Equal([null, "Phone", null], history.Versions.Select(v => v.DeviceName));
    }

    [Fact]
    public async Task Trim_CanBeTurnedOff()
    {
        await using var factory = new NotesApiFactory(settings: Keep(HistoryConfig.KeepAll));
        var             client  = factory.CreateApiClient();
        await client.LoginAsAdmin();
        for (var i = 0; i < 3; i++)
            await client.Push(notes: [Changes.Note(Guid.CreateVersion7())]);

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        var history = await client.PullHistory();
        Assert.Equal((3, 0L), (history.Versions.Length, history.Floor));
    }

    [Fact]
    public async Task Trim_DoesntCountVersionsWithNothingLeft()
    {
        await using var factory = new NotesApiFactory(settings: new Dictionary<string, string> { ["History:KeepVersions"] = "2" });
        var             client  = factory.CreateApiClient();
        var             id      = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(id, title: "1")]);
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await client.Push(notes: [Changes.Note(id, 1, "2")]);
        await client.Push(notes: [Changes.Note(id, 2, "1")]);
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await client.Push(notes: [Changes.Note(id, 3, "3")]);

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        Assert.Equal([["Created 1"], ["Unchanged 1"], ["Edited 3"]], Describe(await client.PullHistory()));
    }

    [Fact]
    public async Task Trim_KeepsTheNewestVersions_HoweverMuchTheyHold()
    {
        await using var factory = new NotesApiFactory(settings: Keep(2));
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             a       = Guid.CreateVersion7();
        var             b       = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push(notes: [Changes.Note(a, title: "A1")]);
        await client.Push([Changes.Group(group, "Work")], [Changes.Note(a, 1, "A2"), Changes.Note(b, title: "B1")]);
        await client.Push(notes: [Changes.Note(b, 2, "B2")]);
        var ids = (await client.PullHistory()).Versions.Select(v => v.Id).ToArray();

        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        var history = await client.PullHistory();
        Assert.Equal([["Created Work", "Edited A2", "Created B1"], ["Edited B2"]], Describe(history));
        Assert.Equal(ids[1], history.Floor);

        // The oldest version still has what it is compared with
        Assert.Equal("A1", history.Notes[0].Before!.Title);

        // Nothing more to trim
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Equal(2, (await client.PullHistory()).Versions.Length);
    }

    [Fact]
    public async Task Trim_LetsTheTombstonesGo()
    {
        await using var factory = new NotesApiFactory(settings: Keep(1));
        var             client  = factory.CreateApiClient();
        var             group   = Guid.CreateVersion7();
        var             deleted = Guid.CreateVersion7();
        var             live    = Guid.CreateVersion7();
        await client.LoginAsAdmin();
        await client.Push([Changes.Group(group, "Work")], [Changes.Note(deleted)]);
        await client.Push([Changes.Group(group, "", 1, true)], [Changes.Note(deleted, 1, deleted: true)]);
        await client.Push(notes: [Changes.Note(live)]);
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);
        Assert.Single((await client.PullHistory()).Versions);

        // Still too young to purge
        var pull = await client.Pull(1);
        Assert.True(Assert.Single(pull.Groups).Deleted);
        Assert.Equal(2, pull.Notes.Length);

        factory.Clock.Advance(TimeSpan.FromDays(91));
        await client.LoginAsAdmin();
        await factory.Services.GetRequiredService<IMaintenanceService>().Run(Ct);

        Assert.True((await client.Pull(1)).Full);
        await using var db = factory.CreateDbContext();
        Assert.Equal([live], await db.Notes.Select(n => n.Id).ToListAsync(Ct));
        Assert.Empty(db.Groups);
    }
}