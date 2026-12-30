# Tests

## Server

`Notes.API.Tests`, with xUnit v3.

- Each test creates its own `NotesApiFactory`: the API on a temporary SQLite file, with the Development settings (so `admin` / `admin` exists) and a `TestClock` in place of `TimeProvider`, so expiry, freshness and lockout windows are tested without waiting.
  - Starting it is most of a test's time, so it is kept cheap: a plain database starts as a copy of one migrated and seeded once per test run (a database with a key, or a file the test made, starts as it is), and passwords are hashed with one iteration instead of 100,000.
  - All tests run in parallel, those of one class too (`parallelMode` in `xunit.runner.json`), so a test shares nothing with another: no static state, and no clearing of every SQLite connection pool.
- `Infrastructure/` has the helpers: `Changes` builds sync change bodies, `TestExtensions` has `Push`, `Pull` and `CreateUser`, `ConnectorExtensions` signs AI apps in (`Connect`, `CreateAccessToken`), `TwoFactorExtensions` turns two-factor authentication on and plays the authenticator app, `PasskeyExtensions` adds and uses passkeys, with `TestPasskey` as the phone that makes and answers them (its properties make wrong answers), and `McpSession` calls the tools through the SDK's own client.
- `Droid/` compiles nine files of the Android app in as links, because a `net11.0` project can't reference an Android one: the text format parser (`TextFormat.cs`), its tables (`TableFormat.cs`), those tables as the widgets draw them (`FittedTable.cs`, `TableMeasure.cs`, and as lines of text `TableText.cs`), the check of links (`LinkHost.cs`), the calculator (`Calc.cs`), the sharing links that the app opens (`ShareLink.cs`) and the update choice (`UpdateSelection.cs`).
- The tests use `xunit.v3.mtp-off`: plain `xunit.v3` 4.x brings Microsoft Testing Platform v2, and `dotnet test` then fails with "Testing with VSTest target is no longer supported".
- Test requests have no remote address, so all anonymous requests of one test share one rate-limit partition (10 a second, 10 logins a minute). Keep a test under 10 logins; turning two-factor authentication on or off, reauthenticating, and everything that asks for a password or a passkey count too (`factory.StoreTwoFactor()` turns two-factor authentication on without any).
- `Guid.CreateVersion7()` ids made in the same millisecond aren't ordered: sort both sides before comparing lists of ids.

## Client

Vitest, in the `node` environment.

- `fake-indexeddb` stands in for IndexedDB, so the Dexie code runs as is.
- The merge, key and tree logic is pure and tested with tables. The sync engine runs against `src/test/fakeSyncServer.ts`, an in-memory copy of the server's sync rules: keep it in step when those rules change.
- There is no `window`: code that adds global listeners must be safe to construct and stop without them.
- `src/utils/textFormat.cases.json` holds the cases both text format parsers, link checks and calculators (TypeScript and C#) are tested against, with tables, tick boxes and number formats. Add a case there for any rule change, not to either test. `src/sync/keys.cases.json` does the same for the sort keys of `sync/keys.ts` and the server's `SortKeys.cs`.

## CI

`build_deploy.yml` runs the server tests and the client's lint, type-check and tests before it builds the image.
