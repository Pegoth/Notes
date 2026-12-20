using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Tests;

/// <summary>
///     Databases of 1.10, whose history is a table of note snapshots.
/// </summary>
public class HistoryConversionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DateTime Start = new(2026,
                                                 12,
                                                 18,
                                                 12,
                                                 0,
                                                 0,
                                                 DateTimeKind.Utc);

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    private readonly Guid _a     = Guid.CreateVersion7();
    private readonly Guid _b     = Guid.CreateVersion7();
    private readonly Guid _group = Guid.CreateVersion7();

    /// <summary>
    ///     Converts the rows of one user, who has the notes <see cref="_a" /> and <see cref="_b" /> and the sessions 1 and 2.
    /// </summary>
    private async Task<List<VersionDbo>> Convert(long floor, params Row[] rows)
    {
        var directory = NotesApiFactory.NewDirectory();
        Directory.CreateDirectory(directory);
        try
        {
            var options = new DbContextOptionsBuilder<NotesDbContext>().UseSqlite($"Data Source={Path.Combine(directory, "notes.db")}",
                                                                                  o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                                                                       .Options;

            await using var db = new NotesDbContext(options);
            await db.Database.MigrateAsync("TwoFactor", Ct);

            var now = ToText(Start);
            await db.Database.ExecuteSqlAsync($"""
                                               INSERT INTO Users (Id, UserName, NormalizedUserName, PasswordHash, IsAdmin, SyncRevision, HistoryFloor, CreatedAt)
                                               VALUES (1, 'bob', 'BOB', 'x', 0, 100, {floor}, {now})
                                               """,
                                              Ct);

            foreach (var id in new[] { 1, 2 })
                await db.Database.ExecuteSqlAsync($"""
                                                   INSERT INTO Sessions (Id, UserId, Kind, TokenHash, CreatedAt, LastSeenAt, ExpiresAt)
                                                   VALUES ({id}, 1, 0, {new[] { (byte) id }}, {now}, {now}, {now})
                                                   """,
                                                  Ct);

            foreach (var id in new[] { _a, _b })
                await db.Database.ExecuteSqlAsync($"""
                                                   INSERT INTO Notes (Id, UserId, Type, Title, SortKey, Pinned, Revision, CreatedAt, UpdatedAt)
                                                   VALUES ({id.ToString().ToUpperInvariant()}, 1, 0, 'Now', 'a', 0, 1, {now}, {now})
                                                   """,
                                                  Ct);

            foreach (var (row, index) in rows.Select((r, i) => (r, i)))
                await db.Database.ExecuteSqlAsync($"""
                                                   INSERT INTO NoteVersions (Id, UserId, NoteId, Revision, Kind, SessionId, SessionKind, DeviceName, CreatedAt, UpdatedAt, Type, Title, Text, Items, GroupId,
                                                                             SortKey, Pinned)
                                                   VALUES ({index + 1}, 1, {row.Note.ToString().ToUpperInvariant()}, {index + 1}, {row.Kind}, {row.Session}, 0, {row.Device},
                                                           {ToText(Start.AddMinutes(row.From))}, {ToText(Start.AddMinutes(row.To ?? row.From))}, {(row.Items is null ? 0 : 1)}, {row.Title},
                                                           {row.Text}, {row.Items}, {row.Group?.ToString().ToUpperInvariant()}, 'a', 0)
                                                   """,
                                                  Ct);

            await db.Database.MigrateAsync(Ct);
            var count = await HistoryConversion.RunAsync(db, Window, Ct);

            // Once, with nothing left of the old history
            Assert.Null(await HistoryConversion.RunAsync(db, Window, Ct));
            Assert.Equal(0, await db.Users.Select(u => u.HistoryFloor).SingleAsync(Ct));

            var versions = await db.Versions.Include(v => v.Notes.OrderBy(c => c.Id)).OrderBy(v => v.Id).ToListAsync(Ct);
            Assert.Equal(count, versions.Count);
            Assert.All(versions, v => Assert.Equal((v.Notes.Count, 0), (v.NoteCount, v.GroupCount)));
            return versions;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, true);
        }
    }

    private static string ToText(DateTime time)
        => time.ToString("O", CultureInfo.InvariantCulture);

    private static string[][] Describe(IEnumerable<VersionDbo> versions)
        => versions.Select(v => v.Notes.Select(c => $"{c.Kind} {c.Before?.Title}>{c.After?.Title}").ToArray()).ToArray();

    /// <summary>
    ///     A row of the old table: the note after the change (before a delete), with the minutes it was started and ended at. The kinds are Created, Edited, Deleted,
    ///     Restored and Imported.
    /// </summary>
    private sealed record Row
    (
        Guid    Note,
        int     Kind,
        string  Title,
        int     From,
        int?    To      = null,
        int?    Session = 1,
        string? Device  = null,
        Guid?   Group   = null,
        string? Text    = "Text",
        string? Items   = null
    );

    [Fact]
    public async Task Deletes_HoldTheNote_AndSplitAVersionAsNow()
    {
        var versions = await Convert(0,
                                     new(_a, 0, "A1", 0),
                                     new(_a, 1, "A2", 1),
                                     new(_a, 2, "A2", 2, Group: _group),
                                     new(_a, 3, "A3", 3),
                                     new(_a, 1, "A4", 4));

        Assert.Equal([["Created >A2"], ["Deleted A2>"], ["Restored >A4"]], Describe(versions));
        Assert.Equal(_group, versions[1].Notes.Single().Before!.GroupId);
    }

    [Fact]
    public async Task Groups_AsTheTimelineDid()
    {
        var versions = await Convert(0,
                                     new(_a, 0, "A1", 0, 5),
                                     new(_b, 0, "B1", 14),
                                     new(_a, 1, "A2", 24),

                                     // Too late, then another session, then the first one again
                                     new(_a, 1, "A3", 35),
                                     new(_b, 1, "B2", 36, Session: 2),
                                     new(_b, 1, "B3", 37));

        Assert.Equal([["Created >A2", "Created >B1"], ["Edited A2>A3"], ["Edited B1>B2"], ["Edited B2>B3"]], Describe(versions));
        Assert.Equal([1u, 1u, 2u, 1u], versions.Select(v => v.SessionId));
        Assert.Equal((3, 3, 2), (versions[0].Revision, versions[0].Notes.First().Revision, versions[0].Notes.Last().Revision));
        Assert.Equal((Start, Start.AddMinutes(24)), (versions[0].CreatedAt, versions[0].UpdatedAt));
        Assert.Equal(DateTimeKind.Utc, versions[0].CreatedAt.Kind);
    }

    [Fact]
    public async Task NewDatabases_HaveNothingToConvert()
    {
        await using var factory = new NotesApiFactory();
        await factory.CreateApiClient().LoginAsAdmin();

        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<NotesDbContext>>().CreateDbContextAsync(Ct);
        Assert.Null(await HistoryConversion.RunAsync(db, Window, Ct));
        Assert.Empty(db.Versions);
    }

    [Fact]
    public async Task OldAndImportedRows_AreOnlyComparedWith()
    {
        var versions = await Convert(4,
                                     new(_a, 4, "A1", 0, Session: null),
                                     new(_b, 0, "B1", 0),
                                     new(_b, 1, "B2", 30),

                                     // The floor
                                     new(_a, 1, "A2", 60),
                                     new(_b, 1, "B3", 90));

        Assert.Equal([["Edited A1>A2"], ["Edited B2>B3"]], Describe(versions));

        // An edit whose note before it is unknown
        Assert.Empty(await Convert(0, new Row(_a, 1, "A2", 0)));
    }

    [Fact]
    public async Task SessionsThatAreGone_AreToldByTheirDevice()
    {
        var versions = await Convert(0,
                                     new(_a,
                                         0,
                                         "A1",
                                         0,
                                         Session: null,
                                         Device: "Phone"),
                                     new(_b,
                                         0,
                                         "B1",
                                         1,
                                         Session: null,
                                         Device: "Phone"),
                                     new(_a,
                                         1,
                                         "A2",
                                         2,
                                         Session: null,
                                         Device: "Tablet"));

        Assert.Equal([["Created >A1", "Created >B1"], ["Edited A1>A2"]], Describe(versions));
        Assert.Equal(["Phone", "Tablet"], versions.Select(v => v.DeviceName));
    }

    [Fact]
    public async Task WhatDidntChange_IsLeftOut()
    {
        var items     = """[{"id":"01935b7e-0000-7000-8000-000000000001","text":"Milk","checked":false,"collapsed":false,"children":[]}]""";
        var collapsed = items.Replace("\"collapsed\":false", "\"collapsed\":true");
        var versions = await Convert(0,
                                     new(_a,
                                         0,
                                         "A",
                                         0,
                                         Text: null,
                                         Items: items),

                                     // Moved without a version of its own, so when isn't known
                                     new(_a,
                                         1,
                                         "A2",
                                         20,
                                         Text: null,
                                         Items: collapsed,
                                         Group: _group),
                                     new(_b, 0, "B", 40),

                                     // Taken back within its version: there is nothing to show
                                     new(_b, 1, "B2", 60),
                                     new(_b, 1, "B", 61));

        Assert.Equal([["Created >A"], ["Edited A>A2"], ["Created >B"]], Describe(versions));

        var edit = versions[1].Notes.Single();
        Assert.Equal((_group, _group), (edit.Before!.GroupId, edit.After!.GroupId));
        Assert.Equal((items, null), (edit.Before.Items, edit.After.Items));
    }
}