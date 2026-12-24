# Server notes

Things learned while building the server that the other pages don't say.

- Aspire 17 accepts both `WithHttpsEndpoint(9852)` and `WithHttpEndpoint(9851)` on the server without clashing with its launch profile. The Aspire CLI is `~/.dotnet/tools/aspire.cmd`.
- The persistence models live directly in `Models/`: a `Models/Notes` namespace would clash with the root `Notes` namespace.
- JSON can put a null into a non-nullable property, so `SyncService`'s checks take nullable parameters (`IsLength(string?)`, `ContainsNull()`), which ReSharper's cleanup leaves alone.
- `Timeout.InfiniteTimeSpan` is −1 ms, so `delay <= TimeSpan.Zero` is true for it: `MaintenanceService` once treated "disabled" as "due" and ran in a tight loop (`MaintenanceTests.Disabled_NeverRuns`).
- A running API locks its DLLs; `dotnet test Notes.API.Tests/Notes.API.Tests.csproj --artifacts-path <a scratch folder>` builds elsewhere, so the tests can run meanwhile.
- The MCP SDK's `WithTools<T>()` can't take schema options, so `McpSetup.WithToolsOf` registers the tools itself.
- A connection of a cloud app can be made in a test browser without leaving for its site: approve with `fetch`, then `fetch` the Authorize address with the ticket and `redirect: "manual"`.
- A SQLite command line comes with the Android SDK (`platform-tools\sqlite3`, 3.50, on PATH). A `-readonly` open of `dev.db` is safe while the API runs; a read-write open checkpoints and removes the WAL when it closes. While the API doesn't run, a `-readonly` open leaves an empty `-wal` and a `-shm` behind, which the next start removes.
- `DatabaseEncryption.Prepare` opens and closes the database at every start, which already moves the `-wal` of a killed server into the file. A test of `DatabaseMigration`'s own closing has to run it without the API (`DatabaseMigrationTests.KilledServer_LeavesItsLastChangesToTheBackup`).
- An older version starts on a newer database without a warning: EF Core only looks for migrations that are missing, not for unknown ones.
