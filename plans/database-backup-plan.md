# Backup before migrations

## Progress

| Step | State |
|---|---|
| Plan | Approved by the user on 2026-12-24 |
| Code and tests | Done: `DatabaseMigration`, `BackupConfig`, 17 tests in `DatabaseMigrationTests` (they fail when a safeguard is taken out) |
| Check with real updates from 1.17.0 | Done on Windows, plain and with a key: the note of a killed 1.17.0 is in the backup, in the updated database and back in 1.17.0. A failing update left the file with the same hash, twice, and 1.17.0 started on it |
| Docs | Done |
| Formatting, commit, push | Done on `dev`, 2026-12-24 |

**Next:** the release (1.19.0). In its status commit, Production in `CLAUDE.md` drops the manual backup before an update with a migration, and the checks above go into `docs/internal/release-checks.md`.

**Open items:**
- Not run on Linux yet: `build_deploy.yml` runs the tests there before it builds the image.
- Production gets its first backup with the first update after 1.19.0 that has a migration. 1.18.1 to 1.19.0 has none.
- If the disk is full, a failed update may not be put back (SQLite then can't empty the `-wal`). The log names the backup to use.

## Context

A new version migrates the database at its first start, on the only copy there is. To be safe today, you stop the container and copy `/data` by hand before an update. EF Core also commits after every single migration, so an update that fails in its second migration leaves a database that neither version is made for.

The start will copy the file first, to `backup/notes.db.20261223172904_Sharing.bak` next to the database (named after the last migration that the database has), and put it back if the update fails. The new version makes the copy, so already the first release with this protects its own update.

Settled with the user (2026-12-24):
- **A failed update** puts the backup back by itself.
- **`-wal` and `-shm`:** SQLite removes them by closing the database. If one is still there afterwards, the start stops.
- **The newest n backups stay**, set in appsettings or the environment (`Backup:Keep`, `Backup__Keep`), 2 by default.
- **EF Core's leftover lock**, from a server killed during a migration, is cleared. Today every later start waits for it forever.

## What a start does

`DatabaseEncryption.Prepare` stays first, so the backup is encrypted like the database. Then the new `DatabaseMigration` class runs:

1. **Read the applied migrations.** None means a new database: migrate as today and skip the rest.
2. **Clear a leftover lock:** if `__EFMigrationsLock` has a row, close the database as in 3a, then delete the row and log a warning.
3. **Back up**, if a migration is pending and `Backup:Keep` isn't 0:
   - a. **Close.** `SqliteConnection.ClearPool` closes the app's last connection, and SQLite then moves the `-wal` into `notes.db` and deletes both files. The server never deletes them itself, because after a crash the `-wal` holds saved changes. If `notes.db-wal` or `notes.db-shm` is still there, the start stops and names it: another program has the database open.
   - b. **Copy** to `backup/notes.db.tmp`, open the copy with the key, run `PRAGMA quick_check`, then rename it. So a `.bak` is always complete and readable.
   - c. **If the name is taken** (you went back to a backup and updated again), it becomes `….2.bak`, `….3.bak`. A backup is never overwritten.
   - d. **Any error stops the start** before the database is changed, for example a full disk.
4. **Migrate**, then run `GroupKeyBackfill` and `HistoryConversion`, which belong to the update.
5. **If step 4 fails:** close as in 3a, move the backup over `notes.db`, log it, and rethrow the original error. Because it is moved and not copied, a container that restarts in a loop doesn't fill the disk. If putting it back fails too, the log names the file to use.
6. **If step 4 succeeds:** delete the oldest backups beyond `Backup:Keep`, by file date. Only files with our own name pattern count, and the new one always stays. A failed delete only logs a warning.

```csharp
var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
string? backup = null;

// Asking a missing file for the lock would create it, and without WAL mode
if (applied.Count > 0)
{
    await ClearLock();
    if (keep != 0 && db.Database.GetMigrations().Except(applied).Any())
        backup = CreateBackup(applied[^1]);
}

try
{
    await db.Database.MigrateAsync();
    await convert(); // GroupKeyBackfill, HistoryConversion
}
catch when (backup is not null)
{
    PutBack(backup);
    throw;
}

if (backup is not null)
    DeleteOld(backup);
```

## Code

| File | Change |
|---|---|
| `Notes.API/Utils/DatabaseMigration.cs` (new) | The steps above. |
| `Notes.API/Models/Configs/BackupConfig.cs` (new) | `int? Keep` with `Validate()`, like `HistoryConfig`: `-1` (`KeepAll`) keeps all, `0` makes none (the way out when there is no room for a copy; nothing is put back then either), lower values stop the start. |
| `Notes.API/Program.cs` | Registers and validates `Backup`. The `MigrateAsync` block calls `DatabaseMigration`, with the two conversions passed in. |
| `Notes.API/Utils/DatabaseEncryption.cs` | `GetConnectionString` gets an optional `pooling` parameter, to open the copy. After encrypting a plain database, a warning if `backup` still holds unencrypted copies, because the key doesn't protect those. |

No change to the API, the protocol, the client or the Docker image. `dev.db` gets its backups in `backup/` in the repo root, which is already git-ignored.

## Tests

New `Notes.API.Tests/DatabaseMigrationTests.cs`. An old database is made with `MigrateAsync("Passkeys")`, as `HistoryConversionTests` does, then the API starts on it as in `EncryptionTests`:
- **Pending migration**, plain and with a key: one backup with the right name, still at `Passkeys`, with the old data and encrypted like the database. The database itself is migrated and in WAL mode, and `backup` holds no other files.
- **Nothing pending** (a new database, and a second start): no `backup` folder.
- **After a crash:** a change that is only in the `-wal` is in the backup.
- **Open elsewhere:** the start stops, with no backup and the database unchanged.
- **Failed update:** a table `Shares` made beforehand lets `NoticeRead` succeed and `Sharing` fail. The file is then byte for byte the old one, and two failed starts leave no copies behind.
- **Names and `Backup:Keep`:** a taken name gets a number; with 2, -1 and 0 the right files stay, and a file of the user's own in `backup` is never touched.
- **Leftover lock:** the start gets through, with a timeout so that a regression fails instead of hanging.

## Docs (same commit)

- `docs/guide/server.md`, "Updating and backing up": what the server does by itself, the space it needs, that it doesn't replace regular backups (same disk, only at updates), and that deleted notes stay in old backups. New: how to go back by hand (stop, remove `notes.db`, `-wal` and `-shm`, copy the backup to `notes.db`, start the old image; changes since the update are lost). "Encrypting the database": backups from before the key stay unencrypted.
- `docs/guide/configuration.md`: `Backup:Keep`. `docs/guide/features.md`: a short section without an image, since there is nothing to see.
- `docs/architecture/server.md`: the startup paragraph, and a section on migrations and backups; `overview.md` names it.
- `docs/internal/server.md`: EF Core commits per migration and takes its lock at every start; a read-only look at a closed database leaves an empty `-wal` and a `-shm` behind.
- `docs/development/setup.md`: where the backups of `dev.db` are. `docs/changelog.md`: a line under Unreleased.

## Order of work

1. On `dev`: copy this plan to `plans/database-backup-plan.md` with a Progress section, and point to it from Status in `CLAUDE.md`.
2. Code and tests, then the check below, then the docs.
3. Formatting pass, build and tests again, commit and push `dev`. No release; at the release, Status in `CLAUDE.md` drops the manual backup before an update with a migration.

## Verification

1. `dotnet test Notes.API.Tests/Notes.API.Tests.csproj`.
2. **A real update from 1.17.0**, which has two migrations pending, all in the scratchpad: unpack it with `git archive v1.17.0`, run it on a database of its own, make a note, and kill the process so the `-wal` stays. Start the current build on that file: the backup has the note, the database is migrated, and no `-wal` or `-shm` is left in `backup`. Once plain, once with `DATABASE_KEY`.
3. **A failed update** on a copy of the same database (with a table `Shares` added): the start stops, the file has the same hash as before, and 1.17.0 starts on it again.
4. `bun run docs:build`, and a look at the changed pages.

Everything above runs on Windows. On Linux, where production runs, the same tests run in `build_deploy.yml` at the release, or earlier if you start it by hand on `dev`.

## Not included

- **Regular backups** while the server runs (daily, for example). They would need SQLite's online backup, which I haven't checked with the encryption. A possible next step.
- **A warning when an older version opens a newer database**, for someone who goes back without putting the backup back.
