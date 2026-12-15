# Notes: implementation plan

## Context

`e:\Sources\VS\CS\Notes` contains only `pre-plan.md`. The goal is a self-hosted, multi-user notes service with:
- plain-text and nested-checklist notes, optional groups and manual ordering;
- a responsive Vue web client;
- an offline-capable Android app (a WebView shell around the web client);
- three native, read-only Android home-screen widgets.

It must follow the house conventions for solution layout, code style, look and feel, packages, debugging and CI/CD. These are written out below as specifications. Progress is recorded in the repo so that any later session can resume at any phase.

**Reference project:** `e:\Sources\VS\CS\Watched\` is the existing project these conventions were taken from.
- When this plan doesn't settle a detail, look there for guidance. Examples: the exact shape of a config file, a component's markup, a workflow step.
- The specifications in this plan take precedence where they differ.
- Read it only; never change it.
- The CLAUDE.md "Reference project" section records the same pointer (§7).

**Machine state (checked):**
- Installed: .NET SDK 11.0.101 (the only SDK), Aspire CLI 17.0.0, `jb` (ReSharper CLI) 2026.3 and bun 1.4.4.
- The Android toolchain (the `android` workload, the Android SDK and a JDK) was installed in P9 through the Visual Studio Installer (§4.6). adb and `sqlite3` now come from the SDK's `platform-tools`.

## Decisions

**Confirmed by the user**
1. **Auth uses server-side sessions.** An opaque random token goes in an HttpOnly, SameSite=Strict cookie, and only its SHA-256 hash is stored. The widget uses a read-only *device session* from the same table.
2. **The Android WebView loads the server URL.** The SPA is a PWA, so the app starts offline after the first online launch, and UI updates arrive with server deploys.
3. **Widgets refresh through a periodic background check** (a platform `JobScheduler` job; ETag/304, network-constrained, 30 min by default, configurable). They also update immediately when the app itself changes data.
4. **The note editor autosaves.**
5. **Ticking works everywhere except the widget.** Checklist entries can be ticked and unticked on the note cards as well as in the editor dialog, with the same cascade to children. Text is edited only in the dialog. The Android widget stays read-only.
6. **Collapse state is part of the note and is synced**, so every device shows the same state. Entries can be collapsed or expanded on the cards and in the editor. The widget follows the saved state but cannot change it.
7. **Hosting:** `https://notes.pegoth.link` on an Unraid server, behind a SWAG reverse proxy (`lscr.io/linuxserver/swag`). This is the root of a subdomain, which the service-worker scope and the cookie path need.
8. **The Android application id is `link.pegoth.notes`.**
9. **The Android minimum version can be higher than 31**, because the target phone runs Android 17. The plan uses API 35 (§4.1).

**Made during planning** (the user can veto any of these when reviewing the plan)
- **Local-first sync:**
  - The SPA keeps data in IndexedDB and syncs by revision.
  - Conflicts are merged automatically: per field, per checklist item, and by line for plain text.
  - Text that cannot be merged produces a "conflict copy" note, so no data is lost.
- **Groups:**
  - A note has at most one group.
  - Groups have a manual order, set in Settings (P11; until then the menu listed them alphabetically). A group can be hidden from the home page.
  - Groups are managed in Settings and can also be created inline from the editor.
  - Deleting a group keeps its notes.
- **Ordering and ids:** manual order uses fractional-index sort keys, and ids are UUIDv7 generated on the client.
- **Admin** is a single `IsAdmin` flag (there is only one role).
- **Android project:**
  - Two different names are involved. The reverse-domain convention applies to the *application id* (`link.pegoth.notes`), which Android uses to identify the installed app, and which can never change afterwards. The .NET project and C# namespace follow .NET naming like the other projects.
  - The project is called `Notes.Droid`, because a `Notes.Android` namespace would shadow the `Android.*` namespaces.
  - Minimum SDK 35 (Android 15), target SDK = the .NET 11 default.
    - At 33 or higher, the platform back API (`OnBackInvokedDispatcher`) replaces the AndroidX Activity package.
    - At 35 or higher, the app is always edge-to-edge, so there is only one insets code path.
    - Together with replacing WorkManager by the platform `JobScheduler` (§4.5), the only AndroidX dependency left is `Xamarin.AndroidX.WebKit`. That removes most of the binding and duplicate-class risk of .NET Android.
- **Tests:**
  - `Notes.API.Tests` uses xUnit v3 for the server; vitest covers the client's sync, merge and tree logic. The house template has none.
  - Why tests here: the sync, merge and auth rules are correctness-critical, and they are hard to exercise by clicking.
  - Why xUnit v3:
    - It is the most widely used .NET test framework, and the ASP.NET Core integration-test docs (`WebApplicationFactory`) use it.
    - v3 is its current major version: tests build as an executable, and `TestContext.Current.CancellationToken` and async fixtures are built in.
    - MSTest 4 or NUnit 4 would work just as well; there is no hard requirement.
  - Why vitest: it reuses the Vite config and aliases, so no separate setup is needed.
- **Enums** are serialized as strings.

---

## 1. Repository, conventions, tooling

### 1.1 Layout
```
Notes/
├─ Notes.slnx              # Notes.API, Notes.Persistence, Notes.Aspire, Notes.API.Tests, Notes.Droid (from P9)
├─ Notes.sln.DotSettings   # ReSharper abbreviations only (API, DB, ID, IP, URL, UI)
├─ dotnet-tools.json       # nswag.consolecore 14.8.0, rollForward false
├─ Dockerfile
├─ .dockerignore
├─ .gitignore
├─ .prettierignore         # contains "Notes.Client/"
├─ CLAUDE.md               # commands, configuration, architecture, reference project, Implementation status
├─ docs/
│  └─ plan.md              # copy of this plan; the spec of record, kept up to date
├─ .github/
│  └─ workflows/
│     ├─ build_deploy.yml
│     └─ android.yml
├─ .vscode/
│  ├─ launch.json
│  ├─ tasks.json
│  └─ extensions.json
├─ Notes.API/
├─ Notes.API.Tests/
├─ Notes.Persistence/
├─ Notes.Aspire/
├─ Notes.Client/           # not in the slnx; bun; formatted by ESLint only
└─ Notes.Droid/            # in the slnx since P9: the .NET MAUI extension debugs only projects of the loaded solution. It needs the android workload, so CI tests Notes.API.Tests alone
```
- **`.gitignore`:**
  - the standard Visual Studio template;
  - `*.env`, `[Ll]ogs/`, `*.DotSettings.user`, `node_modules/`;
  - `.vscode/*` except `settings`, `tasks`, `launch`, `extensions` and `*.code-snippets`;
  - `*.db*` (dev SQLite), `Notes.API/wwwroot/*` except `.gitkeep`, `*.keystore` and `*.jks`.
- **`.dockerignore`:** the Visual Studio Docker template, plus `Notes.Droid/`.
- **Client:** `.gitattributes` contains `* text=auto eol=lf`.
- **No** `Directory.Build.props`, central package management, `global.json`, repo `nuget.config` or `.editorconfig`.
- **Private package feed:** the private `LogWrapper` feed (`https://nuget.pkg.github.com/Pegoth/index.json`) comes from the user-level NuGet config locally. Docker and CI add it with `dotnet nuget add source`.

### 1.2 C# conventions (enforced by the user's global ReSharper settings through Full Cleanup)

**Project settings**
- `net11.0`, `Nullable` and `ImplicitUsings` enabled, no `LangVersion`.
- The API project sets `NoWarn` to `$(NoWarn);CA1860;CA1873;CA2016;IDE0079`.

**Code style**
- File-scoped namespaces.
- Primary constructors; when the parameter list is wrapped, put one aligned parameter per line.
- Target-typed `new()` and collection expressions.
- Expression-bodied members, with `=>` on its own line.
- No braces around a single-statement `if`.
- Aligned `=` in consecutive assignments and initializers.
- Use `#region` to group code.
- Short, sentence-case `//` comments.
- Write helpers as C# 14 `extension(...)` blocks.

**API folders**
| Folder | Contents |
|---|---|
| `Controllers/` | Controllers; `Base/ControllerWithUserBase` exposes `UserId` and `SessionId`. |
| `Authentication/` | The session handler and auth infrastructure. |
| `Diagnostics/` | `Telemetry.cs`, a static class with ActivitySource `"Notes.API"` and `StartActivity(name)`. |
| `Interfaces/` | `I*` interfaces. |
| `Models/Configs/` | `*Config` options classes: nullable properties, a `Validate()` that throws `InvalidOperationException`, default values as constants in the consumer. Bound with `Configure<T>(section)` and validated after `Build()`. |
| `Models/Requests/<Area>/` | `*Request` DTOs. |
| `Models/Responses/<Area>/` | `*Response` DTOs, with nested DTOs in `Sub/*Data`. All DTOs are classes using `required` and `{ get; set; }`, never records. |
| `Services/`, `Utils/` | Services and helpers. |
| `wwwroot/` | Receives the client build. |

**Persistence folders**
- `Models/**/*Dbo.cs`.
- `Configurations/*Configuration.cs` (`IEntityTypeConfiguration`, applied with `ApplyConfigurationsFromAssembly`).
- `Converters/`, `Constants/StateKeys.cs` (`const string X = nameof(X)`), and a flat `Migrations/`.

**Controllers**
- Use `[ApiController]` and `[Route("api/[controller]")]`, and return `Task<IActionResult>`.
- Declare every response with the generic form: `[ProducesResponseType<T>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]`, using `ErrorResponse` for errors.
- Mark parameters explicitly with `[FromQuery]` and `[FromBody]`.
- The last parameter is always `CancellationToken cancellationToken = default`.
- Reads are projected through `Expression<Func<TDbo,TDto>>` helpers. Never return entities.

**EF Core**
- The context defaults to `QueryTrackingBehavior.NoTracking`. For writes, use `.AsTracking()` or `ExecuteUpdateAsync`/`ExecuteDeleteAsync`.
- Split queries are on, and `RelationalEventId.MultipleCollectionIncludeWarning` throws.
- Singletons use `IDbContextFactory`.
- The design-time factory uses `Data Source=../dev.db`.
- **Dates** are stored as UTC ISO strings through `DateTimeStringConverter`: write format `"O"`, read with `InvariantCulture` + `RoundtripKind`.
- **Migrations:** create them from `Notes.Persistence` with `dotnet ef migrations add <Name>`, or `dotnet tool exec dotnet-ef@11.0.x --yes -- migrations add <Name>`. They are applied at startup with `MigrateAsync`.
- **App state:** the `StateStorage` key/value table, accessed through `GetStateValue<T>`/`SetStateValue<T>` on the context. `SetStateValue` does not save.

**Logging and tracing**
- Structured logging with PascalCase placeholders; guard expensive calls with `IsEnabled`.
- Wrap notable operations (sync push/pull, maintenance jobs) in `Telemetry.StartActivity(...)`.

### 1.3 Client conventions

**SFC structure**
- Always `<script setup lang="ts">`.
- Block order (ESLint `vue/block-order`): template → script → script setup → style → scoped style → `<i18n lang="json" locale="en">` → `<i18n lang="json" locale="hu">`.

**i18n**
- Every string exists in **both en and hu**.
- `src/plugins/i18n.ts` holds only:
  - generic words (`cancel`, `save`, `delete`, `close`, `loading`, …);
  - `errors.<code>`;
  - page titles keyed by route path. Write a literal pipe as `String.raw` with `\|`; vue-i18n treats `|` as the plural separator.
- Component strings go in the component's own i18n blocks. When several components need the same text, wrap the shared piece in a component that owns it.

**Code**
- Pinia stores use the options syntax (`useXStore`, id `"x"`), with `persist: true` where state should survive a reload.
- Components are PascalCase. Components, Vue, vue-i18n, router and Pinia APIs are all auto-imported.
- Custom events are kebab-case.
- Dialog visibility uses `defineModel<boolean>`; props and emits are declared type-only.
- Pages use top-level `await`; `App.vue` wraps `router-view` in `<Suspense>`.
- **ESLint:** `eslint-config-vuetify` with `ts: true` plus these overrides:
  - double quotes, no semicolons, no trailing commas;
  - no space before function parentheses;
  - attributes in alphabetical order;
  - top-level `function` declarations;
  - operator line breaks after the operator, except `?` and `:`, which go before.
- **Never** render note content with `v-html`.

**Look and feel**
- Vuetify 4 default colours and MDI font icons.
- Everything is square: `$border-radius-root: 0`, with only pill and circle shapes rounded (`src/styles/settings.scss`). Font is Roboto.
- The app bar is `color="primary" elevation="0"`.
- Dialog footer: destructive action on the left (`variant="plain"`, error colour), then a spacer, Cancel/Close (`plain`), then the primary action (`color="primary" variant="tonal"`).
- **Toolbar buttons:** on mobile, icon-only with a `Tooltip` (which becomes a long-press menu on mobile); on desktop, with text.
- **Destructive actions** go through `ConfirmDialog`, which skips the dialog when Ctrl, Shift, Alt or Meta is held.
- **Notifications** come from `services/alert.ts` and `AlertHolder`: a stack of `v-alert`s at the bottom centre. Success alerts close after 5 s; errors close on click.
- **Shell CSS** (`src/styles/site.css`):
  - `.app-shell { height: 100dvh; overflow: hidden }`;
  - `.app-main` is a flex column with `height: calc(100dvh - var(--v-layout-top))`;
  - `.page` is a flex column, and only the inner content scrolls.
- `public/layers.css` is loaded first and fixes the Vuetify CSS layer order: `@layer vuetify-core, vuetify-components, vuetify-overrides, vuetify-utilities, vuetify-final;`.

### 1.4 Formatting pass
**When it runs**
- **While the plan is being implemented (P1–P10):** only once, at the end of each phase. It does not run after individual changes.
- **After the plan is fully implemented:** once, at the end of every task.
- CLAUDE.md records which of the two rules currently applies.

**Steps**
1. `jb cleanupcode Notes.slnx --profile='Built-in: Full Cleanup'` (covers `Notes.Droid` since P9). Stop the API first: a running `Notes.API` locks its DLLs and the cleanup's build fails.
2. `npx --yes prettier@latest --write '**/*.{js,json}' --no-error-on-unmatched-pattern` (repo root)
3. `bun run lint:fix` in `Notes.Client`
4. Build, type-check and test again.

### 1.5 Ports
| What | Port |
|---|---|
| API http / https | 9851 / 9852 |
| Vite dev server | 9853 (strictPort, host 0.0.0.0) |
| Aspire dashboard https / http | 17257 / 15029 |
| Aspire OTLP / MCP / resource service (https) | 21270 / 23029 / 22102 |
| Aspire OTLP / MCP / resource service (http) | 19100 / 18030 / 20270 |
| Firefox debugger (dashboard / client) | 6000 / 6001 |

---

## 2. Server

### 2.1 Projects and packages
Use these versions, or the latest patch release at implementation time.

**`Notes.API`** (Microsoft.NET.Sdk.Web)
- Properties: `UserSecretsId`, `DockerDefaultTargetOS` = Linux, and the `NoWarn` above.
- Packages:
  - `LogWrapper`, `LogWrapper.Host`, `LogWrapper.Sink.Console` 11.0.0. These come from the private feed, and the console sink has `<TreatAsUsed>true</TreatAsUsed>`.
  - `Microsoft.AspNetCore.OpenApi` 11.0.1, `Scalar.AspNetCore` 3.4.4, `Microsoft.VisualStudio.Azure.Containers.Tools.Targets` 1.23.0.
  - `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `.Extensions.Hosting`, `.Instrumentation.AspNetCore`, `.Instrumentation.Http` and `.Instrumentation.Runtime` 1.21.0; `OpenTelemetry.Instrumentation.EntityFrameworkCore` 1.21.0-beta.2.
- `PasswordHasher<T>` comes from the shared framework.
- Add `public partial class Program;` so tests can use `WebApplicationFactory`.

**`Notes.Persistence`:** `Microsoft.EntityFrameworkCore.Sqlite.Core` 11.0.1 and `SQLite3MC.PCLRaw.bundle` 2.8.0 (P7.2), plus `Microsoft.EntityFrameworkCore.Design` and `.Tools` 11.0.1 with `PrivateAssets` = all.
- SQLite3MC (SQLite3 Multiple Ciphers, MIT) is the SQLite build that can encrypt the file (§2.3 `DATABASE_KEY`). It reads and writes plain files the same way, so Development, the tests and `dev.db` use it too.
- `Microsoft.EntityFrameworkCore.Sqlite` would bring in `SQLitePCLRaw.bundle_e_sqlite3`, plain SQLite without encryption; SQLitePCLRaw 3.0 dropped its free encryption bundles. Two bundles must never be mixed: `dotnet list package --include-transitive` shows only `SQLite3MC.PCLRaw.bundle` and `SQLitePCLRaw.core`.
- The bundle ships native libraries for linux-x64 (the `aspnet` image) and win-x64, and provides `SQLitePCLRaw.batteries_v2`, so Microsoft.Data.Sqlite initializes it without an explicit `Batteries_V2.Init()`.

**`Notes.Aspire`** (Microsoft.NET.Sdk, Exe, with a `UserSecretsId`)
- Packages: `Aspire.Hosting.AppHost`, `Aspire.Hosting.Dotnet` and `Aspire.Hosting.JavaScript` 17.0.1.
- `aspire.config.json` contains `{ "appHost": { "path": "Notes.Aspire.csproj" } }`.
- Launch profiles use the dashboard ports from §1.5.

**`Notes.API.Tests`:** `xunit.v3.mtp-off` 4.x, `xunit.runner.visualstudio` 4.x (needed by `dotnet test` in VSTest mode and by the VS Code test explorer), `Microsoft.NET.Test.Sdk` and `Microsoft.AspNetCore.Mvc.Testing` 11.x. Each test uses a temporary SQLite file.
- `xunit.v3` 4.x pulls in Microsoft Testing Platform v2, which makes `dotnet test` fail in VSTest mode unless `global.json` opts into the new test runner. `xunit.v3.mtp-off` is the same framework without the Testing Platform, so the VSTest adapter runs it and no `global.json` is needed.
- Each test creates its own `NotesApiFactory`: a temporary SQLite file, the Development settings (so `admin`/`admin` is seeded) and a `TestClock` that replaces `TimeProvider`, so expiry, freshness and lockout windows can be tested without waiting.

### 2.2 `Program.cs` pipeline, in order
1. Set up logging: `builder.Logging.UseLogWrapper(builder.Configuration)`, then `AddOpenTelemetry` with `IncludeFormattedMessage` and `IncludeScopes`.
2. `Configure<AuthConfig>("Auth")`, `Configure<MaintenanceConfig>("Maintenance")` and `Configure<ForwardedHeadersConfig>("ForwardedHeaders")`.
3. **Database:**
   - `Database` is required and must end in `.db`; create its folder if it doesn't exist.
   - Register with `AddDbContextFactory<NotesDbContext>(o => o.UseSqlite(connectionString, s => s.UseQuerySplittingBehavior(SplitQuery)))`. `DatabaseEncryption.GetConnectionString` builds the connection string: the plain path without `DATABASE_KEY`, otherwise `file:<path>?cipher=sqlcipher&legacy=4` plus `Password=<key>` (§2.3).
4. **OpenTelemetry:**
   - Resource name: `builder.Environment.ApplicationName`.
   - Metrics: AspNetCore, Http, Runtime.
   - Tracing: the `Notes.API` source, AspNetCore filtered to `/api`, Http, and EFCore.
   - OTLP exporter: if `OpenTelemetry:Endpoint` (and `Protocol`) is set, use it; otherwise use `UseOtlpExporter()` with the standard `OTEL_*` variables.
5. **Services:**
   - `PasswordHasher<UserDbo>` and `MemoryCache`.
   - `ISessionService` and `LoginThrottleService` as singletons; `ISyncService` scoped.
   - `IMaintenanceService` as a singleton, also registered with `AddHostedService(sp => sp.GetRequiredService<IMaintenanceService>())`.
   - `IAuthorizationMiddlewareResultHandler`, which returns JSON `ErrorResponse` bodies.
6. **Authentication and authorization:**
   - One `SessionAuthenticationHandler` class registered under two schemes, `Session` (cookie) and `Device` (`Authorization: Device <token>`).
   - The default scheme is the policy scheme `SessionOrDevice`, which forwards to `Device` when the request has `Authorization: Device` and to `Session` otherwise. `UseAuthentication` then knows the user of widget requests too, before the rate limiter runs. It grants nothing by itself, because every policy authenticates again with its own scheme.
   - Policies: `Session` (the default), `Device`, and `Admin` (Session + `IsAdmin` + `FreshSessionRequirement`).
7. **Rate limiter:**
   - Global partition: authenticated requests (cookie or device token) are keyed by user id at 30 requests/s; anonymous requests are keyed by `RemoteIpAddress` at 10/s.
   - A named `login` policy limits each IP to 10 requests per minute.
   - `OnRejected` returns 429 with `Retry-After` and code `RateLimited`.
8. **JSON:** `AddControllers().AddJsonOptions(JsonStringEnumConverter)`, and the same in `ConfigureHttpJsonOptions` (the OpenAPI generator reads that one).
9. **OpenAPI:** `AddOpenApi` with a schema transformer that:
   - sets `additionalProperties: false` on objects;
   - maps integer CLR types to `integer` and floating-point types to `number`, nullable where appropriate;
   - leaves enums as string enums.
10. Call `Build()`.
11. **Middleware (part 1):**
    - `UseForwardedHeaders`, forwarding For and Proto, with `KnownProxies` and `KnownIPNetworks` from config. Otherwise the per-IP limits would see only the proxy.
    - Security headers: `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin`, `Content-Security-Policy: frame-ancestors 'none'`.
    - `UseStatusCodePages`: an `/api` client error that ASP.NET answers without a body (no endpoint, wrong method or content type) gets an `ErrorResponse`: `NotFound` for 404, `InvalidRequest` otherwise.
    - In Development only: `MapOpenApi()` and `MapScalarApiReference(o => o.Agent = new() { Disabled = true })`.
    - Outside Development only: `UseHttpsRedirection()`. Development needs plain http on :9851 for Android testing.
12. **Static files and SPA:**
    - `/assets/*` is public, cached for 1 year and immutable. Everything else gets `no-cache`: `index.html`, `sw.js`, `workbox-*.js`, `manifest.webmanifest` and icons.
    - Map the `.webmanifest` content type.
    - SPA fallback: any extensionless path outside `/api`, `/scalar` and `/openapi` returns `index.html`.
13. **Middleware (part 2):** `ClientHeaderMiddleware` (§2.5), then `UseAuthentication()`, `UseRateLimiter()`, `UseAuthorization()` and `MapControllers()`.
14. **Startup tasks:**
    - Validate all configs.
    - `DatabaseEncryption.Prepare` checks an existing file against `DATABASE_KEY` and encrypts a plain file once a key is set (§2.3).
    - Apply migrations with `MigrateAsync`; on failure (of this or the previous step), log critical and rethrow.
    - Seed an admin from `DEFAULT_USER`/`DEFAULT_PASS`, only when the `Users` table is empty.
    - `Run()`.

### 2.3 Configuration
The only secret is the optional `DATABASE_KEY`.

| Key | Default and notes |
|---|---|
| `Database` | Required, `*.db`. Dev: `../dev.db`. Docker: `/data/notes.db`. |
| `DEFAULT_USER` / `DEFAULT_PASS` | Seeds an admin when there are no users. Dev: `admin` / `admin`. |
| `DATABASE_KEY` | Optional (P7.2): encrypts the database file. Empty means a plain file (Development, the tests, `dev.db`). Set only in the container's environment (the Unraid template, §5); never in `appsettings*.json`, the Dockerfile or the repo, and never logged. |
| `Auth:CookieName` | `__Host-notes_session`. Dev: `notes_session`, because Chromium rejects `__Host-` on localhost. |
| `Auth:WebSessionDays` / `AppSessionDays` / `DeviceSessionDays` | 30 / 180 / 365, all sliding. |
| `Auth:ReauthenticationMinutes` | 10 (the admin "fresh" window). Dev: 1, so the re-prompt can be tested. |
| `Auth:SessionCacheSeconds` | 60 |
| `Auth:MaxFailedLogins` / `Auth:LockoutMinutes` | 5 / 15, counted per username. |
| `ForwardedHeaders:KnownProxies` / `KnownIPNetworks` | For deployments behind a reverse proxy. |
| `Maintenance:IntervalInMinutes` / `KeepDeletedForDays` / `Disable` | 60 / 90 / false. Dev: `Disable: true`. |
| `OpenTelemetry:Endpoint` / `Protocol` | Optional. |
| `LogSettings` | `{ "LogLevel": "Information", "Sinks": "Console" }`. Dev: `Trace`. |

**Encryption at rest (`DATABASE_KEY`, P7.2; `Utils/DatabaseEncryption.cs`)**
- **Scheme:** the SQLCipher 4 scheme (`cipher=sqlcipher&legacy=4` in a `file:` URI), instead of SQLite3MC's default ChaCha20. DB Browser for SQLite (its SQLCipher edition, SQLCipher 4 defaults) and the `sqlcipher` command line can then open the file with the key. The WAL file is encrypted too.
- **Startup check** (`Prepare`, before `MigrateAsync`), for an existing, non-empty file:
  - Without a key, the file must open plain.
  - With a key, a file that opens with it is done. A file that opens only without it is plain, so it is converted:
    1. `PRAGMA journal_mode = DELETE`: a rekey needs a rollback journal, and leaving WAL moves its content into the file.
    2. Copy the file to `<file>.plain-backup`.
    3. `PRAGMA rekey = <key>`. Pragmas take no parameters, so the key is quoted with `SELECT quote($key)`.
    4. Reopen with the key, `PRAGMA journal_mode = WAL`; `PRAGMA quick_check` must return `ok` and `sqlite_master` must be readable. Only then is the backup deleted; on failure it is kept and startup stops.
  - A file that opens neither way stops startup with "wrong or missing DATABASE_KEY". Wrong keys show up as `SQLITE_NOTADB` when `sqlite_master` is read; the key pragma itself always succeeds.
  - These checks use unpooled connections, so no idle connection blocks the journal-mode switch.
- **What it protects:** a stolen `notes.db` or backup. It doesn't protect against anyone who controls the running server or can read the container's environment (`docker inspect`). The key must be backed up apart from the data: without it the database is lost.
- **Tests** (`EncryptionTests`): a new keyed database isn't `SQLite format 3` and opens only with the key and the SQLCipher settings; a plain database is converted on a keyed restart, keeps its notes and loses the backup; a wrong or missing key stops startup and leaves the file as it was.

API `launchSettings.json`:
- `https` profile: `https://localhost:9852;http://localhost:9851`.
- `http` profile: `http://localhost:9851`.
- A `Container (Dockerfile)` profile.

### 2.4 Database
**Conventions**
- Dates are fixed-width UTC TEXT in `"O"` format.
- Guids are TEXT. Note and group ids are generated by the client.
- `uint` identities are used for server-only tables.

| Table | Columns | Keys and indexes |
|---|---|---|
| Users | Id (uint identity), UserName ≤64, NormalizedUserName (`Trim().ToUpperInvariant()`), PasswordHash, IsAdmin, SyncRevision (long, 0), PurgedRevision (long, 0), CreatedAt, PasswordChangedAt? | UNIQUE NormalizedUserName |
| Sessions | Id (uint), UserId, ParentSessionId?, Kind (`Web`\|`App`\|`Device`), TokenHash BLOB(32), DeviceName? ≤100, UserAgent? ≤512, IpAddress? ≤64, CreatedAt, LastSeenAt, ExpiresAt, ReauthenticatedAt? | UNIQUE TokenHash; IX UserId, ParentSessionId, ExpiresAt; FK UserId and ParentSessionId, both CASCADE |
| Groups | Id (Guid), UserId, Name 1–100, SortKey ≤256 base62, HiddenFromHome, Revision, CreatedAt, UpdatedAt, DeletedAt? | IX (UserId, Revision); FK UserId CASCADE |
| Notes | Id (Guid), UserId, GroupId?, Type (`Text`\|`Checklist`), Title ≤500 (default ''), Text? ≤100k (null for checklists), SortKey ≤256 base62, Pinned, Revision, CreatedAt, UpdatedAt, DeletedAt? | IX (UserId, Revision), IX GroupId; FK UserId CASCADE; FK GroupId SET NULL |
| NoteEntries | NoteId, Id (Guid), ParentId? (null at the root), Position (0-based among siblings), Text ≤2000, Checked, Collapsed | PK (NoteId, Id); FK NoteId CASCADE; FK (NoteId, ParentId) → (NoteId, Id) NO ACTION, with its index |
| StateStorage | Key (PK), Value? | |

**Notes and limits**
- **Checklist entries** (P7.2; until then a JSON `Items` column on Notes):
  - One row per entry. An entry id is unique only within its note, because a conflict copy keeps the entry ids. `Collapsed` is only meaningful on entries with children.
  - The sync and widget DTOs still carry trees (`ChecklistItemData`), so the client didn't change. `SyncMaps.ToItemData(note)` builds the tree from the loaded `NoteDbo.Entries` (by `ParentId`, ordered by `Position`); it is null for text notes and tombstones. `SyncMaps.ToEntries` flattens a validated tree, parents first.
  - The parent FK is `ClientNoAction`: deleting a note cascades through `NoteId`, and a push removes every entry that left the tree itself. With an EF-side cascade, the change tracker could delete an entry that was moved out of a removed parent before it saw the move. EF orders the inserts, updates and deletes across the self-reference (new parents first, moved children before their old parent's delete).
  - The `NoteEntries` migration copies the old JSON into rows with SQLite's `json_tree` (the JSON had camelCase names and lowercase Guids; EF stores Guids in uppercase), then drops `Items` with `ALTER TABLE ... DROP COLUMN`. EF's own `DropColumn` rebuilds the table with foreign keys turned off outside the transaction; the in-place drop keeps the migration in one transaction. Its `Down` doesn't restore the checklists.
- **Group order, hidden groups and pins** (P11):
  - Groups have a manual order with the same sort keys as notes. `HiddenFromHome` keeps a group's notes off the home page and the All widget. `Pinned` notes come first wherever notes are listed.
  - The `GroupOrderAndPins` migration adds the three columns (`SortKey` with the default `''`). At startup, after the migrations, `GroupKeyBackfill` keys every group whose key is empty, tombstones included: per user in alphabetical order (`StringComparer.InvariantCultureIgnoreCase`, then ordinal, then id), so accented names sort like the old menu did, which SQLite's `NOCASE` wouldn't. The keys are the fractional-indexing integer keys `a0`…`az`, `b00`…`bzz`, `c000`…, the ones the client would create.
  - The migration's `Down` drops the columns with `ALTER TABLE ... DROP COLUMN`.
- Checklist limits: at most 2000 items, depth at most 8, item text at most 2000 characters, ids unique within the note.
- **Tombstones:** deleting a note or group sets `DeletedAt` and clears its content (Title becomes '', Text becomes NULL, and a note's entries are deleted). The placement stays: a note's type, sort key and `Pinned`, a group's sort key and `HiddenFromHome`.
- Enums are stored as INTEGER.

### 2.5 Sessions, auth, CSRF

**Tokens and cookies**
- Token: 32 bytes from `RandomNumberGenerator`, encoded base64url. Only its SHA-256 hash is stored, and lookups go through that hash.
- Cookie flags: `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, no `Domain`.
- The cookie always has a `Max-Age` (the WebView drops session cookies when its process dies), and it is re-issued whenever the expiry slides.

**Validation**
- The handler reads the cookie (`Session` scheme) or `Authorization: Device <token>` (`Device` scheme) and resolves it through `ISessionService`. Results are cached in `IMemoryCache` for 60 s, keyed by hash, and the cache entry is evicted on every revoke.
- Claims: `userId`, `sessionId`, `sessionKind`, `userName`, `isAdmin`, `reauthenticatedAt`.
- If `LastSeenAt` is more than 1 h old, update `LastSeenAt`, extend `ExpiresAt` by the lifetime for that kind, and re-issue the cookie.

**Login**
- Verify with `PasswordHasher` and rehash on `SuccessRehashNeeded`.
- An unknown user is verified against a dummy hash, so timing doesn't reveal which names exist.
- Throttling: the per-IP `login` limiter, plus `LoginThrottleService`, which allows 5 failures per username in 15 minutes and then returns 429.
- On success: create a session with `Kind` = Web or App (sent by the client), `DeviceName`, UserAgent, IP and `ReauthenticatedAt = now`; set the cookie.

**Admin freshness:** the `Admin` policy requires `IsAdmin` and a `ReauthenticatedAt` within `Auth:ReauthenticationMinutes`. Otherwise it returns 403 `ReauthenticationRequired`; the SPA shows a password dialog, calls `POST /api/Auth/Reauthenticate`, then retries.

**Revocation**
| Action | Sessions revoked |
|---|---|
| Logout | The current session and its child sessions (the app's widget session) |
| Password change | All sessions except the current one and its children |
| Admin password reset | All of the target user's sessions |
| User deleted | Everything, by cascade |

**Device sessions**
- Created only from an App session, with `POST /api/Account/DeviceSession` (the parent is the current session).
- Valid **only** for `GET /api/Widget`, and that endpoint accepts only device sessions.

**CSRF and client version**
- Every `/api` request except GET and HEAD (including Login, to block login CSRF) must send `X-Notes-Client: <protocolVersion>`, an integer starting at 1.
- Missing header → 400 `MissingClientHeader`. Version below `MinProtocolVersion` → 426 `ClientOutdated`; the SPA then updates its service worker and reloads.
- Device-token requests are exempt.
- No CORS is configured.

**Status codes**
| Status | Meaning and client reaction |
|---|---|
| 401 | Only "session invalid". The SPA goes to `/login` and keeps its local data. |
| 400 `InvalidPassword` | Wrong current password on an authenticated endpoint. |
| 403 `ReauthenticationRequired` | Show the password dialog. |
| Any other 403 | Show an alert. **Never log out on a 403.** |
| 429 | Rate limited; includes `Retry-After`. |

Every error body is `ErrorResponse { code, message? }`, including the bodiless 404, 405 and 415 that ASP.NET itself answers on `/api` (§2.2).

**Admin guards:** an admin cannot delete or demote themselves, and the last admin can never be removed (`Self` / `LastAdmin` errors). `LastAdmin` is checked first, so the only admin gets `LastAdmin`. The check and the change run in one immediate transaction.

**Details settled in P2**
- **Error codes** (`Utils/ErrorCodes.cs`), in addition to those above: `InvalidRequest` (model validation, with the validation messages as `message`), `Unauthorized` (every 401 except login), `Forbidden` (any 403 other than `ReauthenticationRequired`), `TooManyFailedLogins` (the per-username lockout), `RateLimited` (the rate limiter), `NotFound`, `AppSessionRequired` (device session requested from a non-App session).
- **Input rules:** user names are 1–64 characters after trimming, without control characters, and are stored trimmed. New passwords are 8–256 characters. Login only bounds the input lengths (256), so the seeded `admin`/`admin` still works.
- **Lockout:** every password check counts toward the per-username lockout: login, reauthenticate, and the username and password changes. The lockout is keyed by the normalized name that was entered, known or not, and a successful check resets it. The `login` limiter also applies to `PUT /api/Account/UserName`.
- **Device sessions:** creating one revokes the previous device sessions of the same app session, so each app install has one widget token.
- **Session cache:** entries carry a generation number. Every revoke, reauthentication or user change (name, `IsAdmin`, deletion) bumps the generation, so every cached entry is read again on its next use. This also closes the race where a validation reads a session just before it is revoked.
- **Sliding:** the cookie's `Max-Age` is the remaining lifetime in whole seconds, rounded up.
- **Maintenance:** P2 adds the service with the expired-session job; P4 adds the tombstone purge.

### 2.6 API contract
| Method and route | Auth | Request → response | Status codes |
|---|---|---|---|
| GET `/api/Info` | anonymous | → `InfoResponse {version, protocolVersion, minProtocolVersion}` | 200 |
| POST `/api/Auth/Login` | anonymous, `login` limiter | `LoginRequest {userName, password, kind, deviceName?}` → `MeResponse`, plus the cookie | 200, 400, 401 `InvalidCredentials`, 429 `RateLimited`/`TooManyFailedLogins` |
| POST `/api/Auth/Logout` | Session | revokes the current session and its children, clears the cookie | 204 |
| GET `/api/Auth/Me` | Session | → `MeResponse {userId, userName, isAdmin, sessionId, sessionKind, freshUntil?}` | 200, 401 |
| POST `/api/Auth/Reauthenticate` | Session, limiter | `ReauthenticateRequest {password}` → `ReauthenticateResponse {validUntil}` | 200, 400, 429 |
| PUT `/api/Account/UserName` | Session, limiter | `ChangeUserNameRequest {newUserName, password}` | 204, 400, 409 `UserNameTaken`, 429 |
| PUT `/api/Account/Password` | Session, limiter | `ChangePasswordRequest {currentPassword, newPassword}`; revokes the other sessions | 204, 400 |
| GET `/api/Account/Sessions` | Session | → `SessionData[] {id, kind, deviceName?, userAgent?, ipAddress?, createdAt, lastSeenAt, expiresAt, isCurrent, parentSessionId?}` | 200 |
| DELETE `/api/Account/Sessions/{id}` | Session | revoking the current session also clears the cookie | 204, 404 |
| POST `/api/Account/LogoutEverywhere` | Session | revokes every session, including the current one | 204 |
| POST `/api/Account/DeviceSession` | Session (App kind only) | `DeviceSessionCreateRequest {deviceName}` → `DeviceSessionCreateResponse {sessionId, token, expiresAt}`; replaces this app session's previous device sessions | 200, 403 `AppSessionRequired` |
| GET `/api/Sync?since={long}` | Session | → `SyncPullResponse {cursor, full, groups: GroupData[], notes: NoteData[]}` | 200, 400 |
| POST `/api/Sync` | Session | `SyncPushRequest {groups: GroupChangeData[], notes: NoteChangeData[]}` (≤200) → `SyncPushResponse {groups: GroupSyncResultData[], notes: NoteSyncResultData[]}` | 200, 400, 413 `TooManyChanges` |
| GET `/api/Widget` | Device | `If-None-Match` → `WidgetResponse {revision, groups: WidgetGroupData[], notes: WidgetNoteData[]}` + `ETag: "<SyncRevision>"` | 200, 304, 401 |
| GET `/api/Admin/Users` | Admin | → `AdminUserData[] {id, userName, isAdmin, createdAt, lastSeenAt?, noteCount}` | 200, 403 |
| POST `/api/Admin/Users` | Admin | `AdminUserCreateRequest {userName, password, isAdmin}` → `AdminUserData` | 200, 409 |
| PATCH `/api/Admin/Users/{id}` | Admin | `AdminUserUpdateRequest {userName?, isAdmin?}` | 204, 400 `Self`/`LastAdmin`, 404, 409 |
| PUT `/api/Admin/Users/{id}/Password` | Admin | `AdminPasswordResetRequest {newPassword}`; revokes the target's sessions | 204, 404 |
| DELETE `/api/Admin/Users/{id}` | Admin | deletes the user's data by cascade | 204, 400 `Self`, 404 |

`MeResponse.freshUntil` (added in P3) is when the session's reauthentication window ends, or null if the session was never reauthenticated. Login sets it too, because a password login counts as a reauthentication. The client uses it to colour the Admin menu item.

**Entity and change DTOs**
- `GroupData {id, name, sortKey, hiddenFromHome, revision, createdAt, updatedAt, deleted}`
- `NoteData {id, groupId?, type, title, text?, items?: ChecklistItemData[], sortKey, pinned, revision, createdAt, updatedAt, deleted}`
- `ChecklistItemData {id, text, checked, collapsed, children}`
- `GroupChangeData {id, baseRevision?, deleted, name, sortKey, hiddenFromHome}`
- `NoteChangeData {id, baseRevision?, deleted, groupId?, type, title, text?, items?, sortKey, pinned}`. These carry the full state, not a diff.
- `sortKey`, `hiddenFromHome` and `pinned` came in P11. They are required, so a push without them fails with 400; protocol 2 (§2.7) keeps the cached 1.0 SPAs from sending such pushes.

**Result and widget DTOs**
- `*SyncResultData {id, status: Applied|Conflict|Rejected, group?|note? (the full server entity), error?, message?}`
- `WidgetGroupData {id, name, hiddenFromHome}`
- `WidgetNoteData {id, groupId?, type, title, pinned, text?, items?}`. Only live notes, already sorted (pinned first). The items include `collapsed`.

### 2.7 Sync rules (server)
The server is a plain optimistic-concurrency store. All merge policy lives in the client.

**Pull**
- Runs in a *deferred* SQLite transaction (a consistent WAL snapshot).
- First read `SyncRevision` and `PurgedRevision`; that `SyncRevision` becomes the returned `cursor`.
- `full = since == 0 || since < PurgedRevision || since > SyncRevision`. The last case means the database was restored.
- A full pull returns all live rows. Otherwise it returns every row with `Revision > since`, including tombstones.

**Push**
- Runs in one immediate transaction (`BeginTransactionAsync`), groups first and then notes.
- The user row is loaded tracked. `newRevision = ++SyncRevision` once per push, and only when something is applied.
- Per entity:
  | Situation | Result |
  |---|---|
  | The id belongs to another user | Rejected, `IdConflict` (never leak that row) |
  | Validation fails | Rejected, `Invalid` |
  | Row missing | Create it ("edit beats delete"); a delete of a missing row is a no-op and counts as Applied |
  | `baseRevision == Revision` | Apply the update or tombstone |
  | Otherwise | Conflict, returning the server entity |
- Applied results always return the full server entity.
- When a group is tombstoned, its live notes get `GroupId = null` and the same revision.
- A note that references a missing or tombstoned group is applied with `groupId = null`.
- `sortKey` must match `^[0-9A-Za-z]{1,256}$`. The server never generates sort keys. Groups (since P11) follow the same rule. Wherever the server orders notes or groups, it sorts in memory with `StringComparer.Ordinal`, then by id; notes put the pinned ones first. The one exception is `GroupKeyBackfill` (§2.4), which gives the groups of older databases their first keys.

**Widget endpoint:** `ETag` is `"<SyncRevision>"` and `Cache-Control: no-cache`. A matching `If-None-Match` returns 304. Otherwise it returns live groups and live notes in their manual order, pinned notes first.

**Details settled in P4**
- **Validation:**
  - A malformed body fails the whole push with 400 `InvalidRequest`: bad JSON, a missing required property, a null array or a null change.
  - Everything else is checked per change and gives `Rejected` with `error: Invalid` and the reason in `message`. The change DTOs carry `[ValidateNever]`, so MVC's implicit `[Required]` (which also rejects empty strings) doesn't apply to them.
  - Rules: the id isn't `Guid.Empty`; a group name is 1–100 characters, not blank, without control characters, and is stored as sent (not trimmed); a group sort key follows the note rule (P11); a title is at most 500 characters and may be empty; a text note needs `text` (at most 100 000 characters, may be empty) and no `items`; a checklist needs `items` and no `text`; the checklist limits from §2.4 apply, with root entries at depth 1, and an entry id isn't `Guid.Empty`; the sort key matches `^[0-9A-Za-z]{1,256}$`.
  - A null checklist entry or a null `children` list rejects only that change (`Invalid`); it isn't a malformed body.
  - Deletes are checked for the id only.
- **Limits:** more than 200 changes (groups and notes together) gives 413 `TooManyChanges`. The 200-change cap doesn't bound the body size, so Kestrel's 30 MB request limit still applies; P5 may also split batches by size.
- **Results:**
  - `message` explains an `Invalid` rejection; it is for diagnostics, not for display.
  - Rejected results never carry an entity.
  - An Applied delete of a row the server doesn't have carries no entity either. The client drops the record.
- **No-op changes:** an update identical to the server row, or a delete of a tombstone, is Applied without a new revision when its base revision matches. With an outdated base it is a Conflict like any other change; the client resolves it (§3.7 echo detection, §3.8 "deleted on both sides").
- **Tombstones:** a note tombstone also clears `GroupId`; type, sort key and `pinned` stay. A group tombstone keeps its sort key and `hiddenFromHome`. An update based on a tombstone's revision brings it back (edit beats delete).
- **Group delete:**
  - The notes moved out of the group keep their `UpdatedAt`; only `GroupId` and `Revision` change.
  - A note change in the same push whose base is the note's revision from before the move still applies, instead of conflicting with the move.
  - So live notes only ever reference live groups of the same user.
- **Times:** `CreatedAt` and `UpdatedAt` are server times.
- **Pull:**
  - EF's `BeginTransactionAsync` is `BEGIN IMMEDIATE` on SQLite, so the deferred snapshot uses `DatabaseFacade.BeginDeferredTransactionAsync` (`Utils/Extensions.cs`, `SqliteConnection.BeginTransaction(deferred: true)`). The widget endpoint uses it too.
  - `since` defaults to 0; a negative value gives 400 `InvalidRequest`. Rows are ordered by revision.
- **Widget:** groups are sorted by key, then by id (alphabetically until P11). `If-None-Match: *` also gives 304. A 304 repeats the ETag and `Cache-Control`.
- **Error codes:** `TooManyChanges` (413), and `IdConflict` and `Invalid`, which appear only as sync result errors. All three have `errors.<code>` strings.

**Details settled in P11**
- `ClientProtocol.Current` and `Minimum` are both 2. A 1.0 SPA still cached by a service worker sends `X-Notes-Client: 1`, gets 426 and updates itself (§3.10), instead of pushing notes without `pinned`, which would unpin them. Device-token requests send no header, and the app's widget code ignores fields it doesn't know.
- An update that changes only `sortKey`, `hiddenFromHome` or `pinned` is a change like any other (new revision); identical values are a no-op.

### 2.8 Maintenance service
- A `BackgroundService` exposed through an interface (singleton and hosted). It reacts to config changes through `IOptionsMonitor`, and stores its last run in `StateStorage` (`StateKeys.LastMaintenance`) so a restart doesn't run it again early.
- Jobs, each wrapped in a telemetry span:
  1. Delete expired sessions.
  2. Per user, in one transaction: find tombstones older than `KeepDeletedForDays`, set `PurgedRevision = max(PurgedRevision, highest purged revision)`, then delete them. "Older" compares `DeletedAt` with now minus `KeepDeletedForDays` (P4).

### 2.9 Aspire AppHost (`Notes.Aspire/AppHost.cs`)
```csharp
var server = builder.AddDotnetProject("server", "../Notes.API/Notes.API.csproj")
                    .WithHttpsEndpoint(9852)
                    .WithHttpEndpoint(9851)   // verify there is no clash with launch-profile endpoints
                    .WithExternalHttpEndpoints();
var web = builder.AddViteApp("webfrontend", "../Notes.Client")
                 .WithBun(false)
                 .WithHttpEndpoint(9853)
                 .WithReference(server)
                 .WaitFor(server);
// AddViteApp adds an npm installer even with WithBun(false): remove every JavaScriptPackageInstallerAnnotation
// resource from builder.Resources and the annotation itself from web.Resource.Annotations
server.PublishWithContainerFiles(web, "wwwroot");
builder.Build().Run();
```

---

## 3. Web client (`Notes.Client`)

### 3.1 Packages and config
**Dependencies**
- Existing set: `@fontsource/roboto ^5.3.1`, `@mdi/font 7.4.47`, `@vueuse/core ^15.1.0`, `axios ^1.22.0`, `pinia ^4.1.0`, `pinia-plugin-persistedstate ^4.7.1`, `vue ^3.5.47`, `vue-i18n ^11.4.27`, `vue-router ^5.6.1`, `vuetify ^4.4.0`.
- New: `dexie ^4.4.7`, `fractional-indexing ^4.0.0`, `uuid ^14.0.3` (v7), `node-diff3 ^4.0.0` (all four added in P5), `vue-draggable-plus ^0.6.1` (P6).

**devDependencies**
- Existing set: `@intlify/eslint-plugin-vue-i18n ^4.5.1`, `@intlify/unplugin-vue-i18n ^11.2.9`, `@tsconfig/node22 ^22.0.7`, `@types/node ^26.6.11`, `@vitejs/plugin-vue ^6.1.1`, `@vue/tsconfig ^0.9.1`, `eslint ^10.16.0`, `eslint-config-vuetify ^4.7.2`, `npm-run-all2 ^9.1.0`, `sass-embedded ^1.109.0`, `typescript ~6.0.3` (vue-tsc and typescript-eslint don't support TS 7 yet), `unplugin-auto-import ^21.1.0`, `unplugin-fonts ^2.1.0`, `unplugin-vue-components ^32.1.0`, `vite ^8.4.2`, `vite-plugin-vuetify ^2.1.3`, `vue-tsc ^3.4.1`.
- New: `vite-plugin-pwa ^2.0.0` (P8), `vitest ^5.1.2`, `fake-indexeddb ^6.2.9` (P5).
- `overrides`: `{ "glob": "^15.0.0" }`. The lockfile is the text `bun.lock`.

**Scripts**
- `dev` = `vite`
- `build` = `run-p type-check "build-only {@}" --`
- `build-only` = `vite build`
- `type-check` = `vue-tsc --build --force`
- `lint` = `eslint`; `lint:fix` = `eslint --fix`
- `test` = `vitest run`
- `generate:api` = `dotnet tool run nswag run src/models/api.nswag && eslint --fix src/models/api.ts`
- `restore:dotnet-tools` = `dotnet tool restore --tool-manifest ../dotnet-tools.json`
- `publish:local`: build, then copy `dist` into `../Notes.API/wwwroot`.

**`vite.config.mts`**
- Plugin order:
  1. `VueRouter({ dts: "src/typed-router.d.ts", caseSensitive: false })` from `vue-router/vite`
  2. `Vue({ template: { transformAssetUrls } })`
  3. `Vuetify({ autoImport: true, styles: { configFile: "src/styles/settings.scss" } })`
  4. `Fonts` (fontsource Roboto 400/500/700)
  5. `AutoImport` (`vue`, `vue-i18n`, `VueRouterAutoImports`, pinia `defineStore`/`storeToRefs`; `dts: "src/auto-imports.d.ts"`, `eslintrc.enabled`, `vueTemplate`)
  6. `Components({ dts: "src/components.d.ts" })`
  7. `VueI18nPlugin()`
  8. `VitePWA` (§3.10)
- Other settings:
  - `define: { "process.env": {} }` and alias `@` → `src`.
  - `server: { host: "0.0.0.0", port: 9853, strictPort: true, proxy: { "/api": { target: "https://localhost:9852", changeOrigin: true, secure: false, ws: true } } }`.
  - A vitest block running `src/**/*.test.ts` in the `node` environment, with `fake-indexeddb/auto` as its setup file (an in-memory IndexedDB for Dexie).

**Other files**
- **tsconfig:**
  - `tsconfig.json` references `tsconfig.node.json` and `tsconfig.app.json`.
  - The app config extends `@vue/tsconfig/tsconfig.dom.json` with `noUncheckedIndexedAccess`, target and lib `ES2024`, and the `@/*` path. Its `vueCompilerOptions.plugins` lists `vue-router/volar/sfc-typed-router` and `vue-router/volar/sfc-route-blocks`.
  - The node config extends `@tsconfig/node22` and includes `vite.config.*` and `vitest.config.*`.
- **`eslint.config.js`:**
  - `vuetify({ ts: true }, { plugins: { vue, vueI18n }, rules })`, with these rules:
    - `@stylistic/quotes` double (avoidEscape);
    - `@stylistic/comma-dangle` never;
    - `@stylistic/space-before-function-paren` never;
    - `@stylistic/spaced-comment` always (markers `/`, `#region`, `#endregion`);
    - `@stylistic/operator-linebreak` after (`?` and `:` before);
    - `vue/block-order` as in §1.3.
- **`env.d.ts`:** `/// <reference types="vite/client" />`, and from P8 `vite-plugin-pwa/vanillajs`.
- **`index.html`:** loads `/layers.css`, has a `theme-color` meta tag and the title "Notes".
- **`src/models/api.nswag`:** generates from `https://localhost:9852/openapi/v1.json`, DTO interfaces only (`generateClientClasses: false`, `typeStyle: Interface`, `markOptionalProperties: true`), `enumStyle: StringLiteral`, **`dateTimeType: string`** (no automatic date conversion; format with `d(new Date(iso), ...)` where shown), output `api.ts` with the header `/* eslint-disable */`.
- **Client `.vscode/`:**
  - `settings.json`: file nesting, ESLint fix on save, autosave on focus change;
  - `extensions.json`: `vuetifyjs.vuetify-vscode` and `vue.volar`;
  - an Edge launch config on 9853 with its own profile;
  - a `bun: dev` background task.

**`src/` structure**
- `plugins/` (`index`, `vuetify`, `i18n`, `pinia`), `router/index.ts`
- `services/` (`api.ts`, `apiError.ts`, `alert.ts`, `reauth.ts`, `pwa.ts`, `storage.ts`, `native.ts`)
- `stores/` (`app`, `session`, `notes`, `sync`)
- `db/` (`database.ts`, `useLiveQuery.ts`)
- `sync/` (`engine.ts`, `merge.ts`, `textMerge.ts`, `checklistMerge.ts`, `keys.ts`), each with a `*.test.ts` next to it
- `test/fakeSyncServer.ts`: an in-memory server with the §2.7 rules, for the engine tests
- `utils/checklistTree.ts` (limits and tree helpers from P5; P7 adds the editor operations), `composables/useTreeDrag.ts`
- `components/`, `pages/`, `styles/`, `models/`

**Vuetify:** `createVuetify({ locale: { locale: "en", fallback: "en", messages: { en, hu } }, theme: { defaultTheme: "system" } })`. `App.vue` applies the persisted theme (`isDarkMode`, default `false`, so light).

### 3.2 Shell and navigation
**`App.vue`** contains:
- `v-app.app-shell`.
- `Menu`. On `/login` it is rendered with `:has-drawer="false" :has-account="false"`.
- `v-main.app-main`, holding `router-view` inside `<Suspense>` with `t("loading")` as the fallback.
- `AlertHolder`, `ReauthDialog` and `ReloadPrompt`.

**App bar** (`Menu.vue`), left to right:
- **Prepend:** `v-app-bar-nav-icon`, which toggles the persisted `appStore.isDrawerOpen`.
- **Append:**
  - `SyncStatus`: an icon with a tooltip saying synced, syncing, offline, N pending or error.
  - Language `v-select` with `variant="underlined"`, `prepend-inner-icon="mdi-earth"`. Each language name is shown in its own language. A watcher syncs `<html lang>`, the Vuetify locale and the i18n locale.
  - `DarkModeToggle` (`mdi-theme-light-dark`, with a tooltip).
  - `UserMenu` (`mdi-account`) containing:
    - the user name;
    - **Admin**, shown only to admins and coloured `error` when not fresh;
    - **Logout**.

**Drawer**
- The default `v-navigation-drawer` behaviour: it becomes an overlay below the Vuetify 4 `lg` breakpoint (1145 px) and closes on navigation.
- Contents: `v-list nav` with `d-flex flex-column h-100`:
  - **Notes**: `mdi-note-multiple-outline`, links to `/`.
  - **Groups**: a header-only `v-list-group` with icon `mdi-folder-multiple-outline`; its open state is persisted through `v-model:opened` on the `v-list`, which needs `open-strategy="multiple"` (the default `list` strategy closes groups when a link item becomes active).
    - One child per group, in the manual order (alphabetical until P11), with icon `mdi-folder-outline`, linking to `/groups/<id>`. A group hidden from the home page has an `mdi-eye-off-outline` mark at the end.
    - A disabled "No groups yet" item when there are none.
  - `v-spacer`, `v-divider`.
  - **Settings**: `mdi-cog-outline`, links to `/settings`; it sits at the bottom.

**Stores**
- `appStore` (persisted): `isDarkMode`, `isDrawerOpen`, `locale`, `openedMenuGroups` (the open drawer groups, default `["groups"]`).
- `sessionStore` (persisted): `{ userId, userName, isAdmin, freshUntil }`. This lets the app open the right local DB while offline. `ReauthDialog` updates `freshUntil` from `ReauthenticateResponse.validUntil`.

**Router**
- `createWebHistory("/")` with auto routes.
- Guard:
  - Any route not marked `definePage({ meta: { public: true } })` requires a cached session user; otherwise redirect to `/login?redirect=…`.
  - Routes marked `meta: { admin: true }` (`/admin`) also require `isAdmin`; others are sent to `/`.
  - `/login` while signed in goes straight to its redirect target.
  - The `redirect` query is followed only when it is a local path (starts with `/` but not `//`); otherwise it is `/`.
- Workaround: on "Failed to fetch dynamically imported module", reload once, using a localStorage flag.

**Page titles:** `PageTitle` (renderless) sets `document.title` to `"<title> | Notes"`.

### 3.3 Pages
- **`login.vue`** (public):
  - A centred card, at most 400 px wide, with username (`mdi-account-key`) and password (`mdi-lock-outline`, with an eye toggle).
  - Inside the app, it sends `kind: App` and the device name from the bridge.
  - On success: open the per-user DB, run the first sync, then redirect.
- **`index.vue`:**
  - Toolbar (P7.1, P17): the **Filter** field (§3.4), which takes the room the buttons leave, then **New note** (`mdi-note-plus-outline`) and **New checklist** (`mdi-checkbox-marked-outline`). Icon-only with tooltips on mobile. From P7.1 to P17 the toolbar was at the top right and started with the View select, which P17 moved to Settings → This device.
  - Then the notes: the pinned ones first in their own `NotesGrid`, then the rest (§3.4). The home page leaves out the notes of groups hidden from it (P11).
- **`groups/[id].vue`:** the same view, filtered to one group.
  - The title is the group name.
  - New notes default to this group.
  - An unknown or deleted group redirects to `/`.
- **`settings.vue`** sections, in this order (Groups first since P7.1):
  - **Groups** (`#groups`): add (at the end), rename, delete (confirm dialog; notes are kept). Since P11 also a drag handle to reorder them and an eye button that hides a group from the home page and the All widget ("not on the home page" in its subtitle).
  - **This device** (`#device`, P15): the **Notes view** select (Card or Continuous, §3.4; in the notes toolbar until P17), then the switch "Open notes only with Editor button" (§3.4; "… with the Edit button" until P17). Both are kept in the app store, so in the browser's local storage, like the theme.
  - **Account:** change username and password.
  - **Sessions:** kind icon, device, last seen, a "current" badge, revoke, and "Log out everywhere".
  - **Sync and storage:** unsynced count, last sync, the space used on the device (P15), `storage.persist` status, "Sync now".
  - **Android app** (only when the bridge is present): widget refresh interval (off, 15 min, 30 min, 1 h, 2 h, 6 h) and a server-URL button that opens the native settings.
  - **About:** server version and protocol, and the client version, protocol and build time (the version comes from `package.json`; both are injected through Vite `define` as `VITE_APP_VERSION` and `VITE_BUILD_TIME`).
- **`admin.vue`** (admin only):
  - `v-data-table-virtual` with columns name, admin, created, last seen, note count and actions (toggle admin, reset-password dialog, delete through `ConfirmDialog`).
  - An "Add user" dialog with name, password entered twice, and an admin checkbox.

### 3.4 Notes grid and ordering
**Layout**
- Row-major CSS grid, so reading order matches the manual order: `repeat(auto-fill, minmax(260px, 1fr))` with a 16 px gap.
- **View modes** (P7.1), chosen with the Notes view select (Settings → This device since P17, the notes toolbar before) and kept per device in the persisted app store (`appStore.notesView`, like the theme and the language):
  - **Card** (the default): cards are capped at about 360 px tall, and their content scrolls inside them (thin scrollbar). Nothing is cut off.
    - On touch screens (`pointer: coarse`, P11) the scrollbar is always shown: a 4 px `::-webkit-scrollbar`. Chromium ignores those rules while `scrollbar-width` is set, so it is `auto` there.
  - **Continuous:** one full-width column (`minmax(0, 1fr)`); every card is shown whole (`NoteCard` `full`: no height cap, no title clamp).
- Dragging works the same in both modes.
- **Pinned notes** (P11) come first, in their own `NotesGrid` (16 px above the others), each section with its own `VueDraggable`, so a drag stays within its section.
- **Pull down to sync** (P11): on touch screens Vuetify's `VPullToRefresh` wraps the notes and runs `syncStore.syncNow()`, like the sync button. The scroll area has `overscroll-behavior-y: contain`, so the browser doesn't reload the page instead. Details below.

**Card content**
- A header row: the title (clamped to 3 lines in Card mode), and an **Edit** button (`mdi-pencil-outline`, with a tooltip) at the top right that pushes `?note=<id>`. Since P17 the button is there only while the device's setting "Open notes only with Editor button" is on, because otherwise a click on the card opens the note. A card with no title, no pin and no Edit button has no header row; its content starts 12 px down instead (before P17 the row was always there).
- A pinned note has an `mdi-pin` marker (label "Pinned") before Edit (P11).
- The content:
  - text notes: `pre-wrap`, with their formats (P12, §3.11), separator lines (P13, §3.11) and code (P16, §3.11);
  - checklists: every *visible* entry, indented by depth, with checked entries muted and struck through. Children of collapsed entries are hidden. Entry texts show their formats too (P12), and a separator entry is only its line (P13).
- A group chip (home page only).
- A drag handle (`mdi-drag`).
- **Opening by a click** (P11, a setting since P15): unless the device's setting "Open notes only with Editor button" (`appStore.openWithEditOnly`, Settings → This device) is on, a click on the card opens the editor, with a pointer cursor. Until the setting is saved, it starts on below 600 px (`xs`, where P11 let only Edit open a note) and off from 600 px. A click that ends a text selection, or lands on a control (`a`, `button`, `input`, `textarea`, `[role=button]`) or on an entry's text, doesn't open it. It is a plain `click` listener: `@click` on `v-card` would make the card a link, with a ripple over text being selected. From P7.1 to P11 the card had no click handler at all.

**Filter** (P17, `utils/noteSearch.ts`)
- The toolbar's Filter field (`mdi-magnify`, clearable) narrows the page's notes on this device only; nothing is stored or synced. It applies 150 ms after typing stops, and a change of group (or of page) empties it.
- Matching notes are shown whole and in their usual order, in their pinned and other sections; dragging works as in a group view (`keyForDrop` uses the global order). With no match, the empty state says "No notes match the filter."
- The query is split into words, and a note must contain every one, in its title or its content. The content is what the card shows: text without format tags and separator lines, and every checklist entry, the children of collapsed ones too. Group names aren't searched.
- Both sides are folded: lower case, accents dropped (NFD without marks), so "bevasarlas" finds "Bevásárlás".
- A word matches anywhere as typed (also inside a word), or, from the start of a word, with typing errors (a missing, extra or wrong character, or two swapped ones, as an optimal string alignment distance with a free end): none up to 4 characters, 1 from 5, 2 from 9. Errors inside a word aren't tried, and short words get none, because they would match too much.
- The folded text of each note is cached per record object (a `WeakMap`), so typing only runs the matching.
- **Highlighting:** the matches are marked on the cards (`.search-match`, a yellow background that keeps the text's own colour, lighter in the dark theme): in the title, in text (across format runs, in inline code and in code blocks) and in checklist entries. `findMatches` finds them as the filter does, maps them back through the folding (a lone accent stays with its letter) and joins overlapping ones; a match with typing errors goes on to the end of its word. `NotesGrid` provides the terms (`composables/useHighlight.ts`), so the editor's preview, outside the grids, marks nothing. `HighlightedText` draws the pieces; `FormattedText` finds the matches in the text its runs show together and gives each run its share, and plain checklist entries use `HighlightedText` only while the filter has terms. Matches in collapsed entries stay hidden, and rows past the preview's first batches are marked when they render. On a 100 000-character note it takes 16–40 ms per filter change.

**Interactive checklist preview** (`ChecklistPreview`, also the editor's preview of a checklist since P12; text is never editable here)
- Each entry has a compact checkbox (`mdi-checkbox-blank-outline`/`mdi-checkbox-marked-outline`). Toggling it applies the same cascade as the editor (§3.6), through the same `checklistTree.ts` function and the same field-level Dexie write, so it syncs like any other edit.
- Clicking an entry's text toggles it the same way (since P11 the text is only as wide as itself, `flex: 0 1 auto`, so the rest of the row opens the editor like the rest of the card), unless text is selected (`getSelection()`), so selecting to copy doesn't tick it. This is only on the cards; the editor's rows are unchanged.
- Entries with children have a chevron (`mdi-chevron-right`/`mdi-chevron-down`) that toggles the synced `collapsed` flag.
- A row is one line of text (24 px), spaced like the lines of a text note; both controls are as tall as the row and 40 px wide on touch screens (since 2026-12-13; before that they were 40 px squares on touch screens, which spaced the entries far apart).
- **Rendering cost:** rows have `content-visibility: auto`, and the preview renders 100 rows at a time: an IntersectionObserver sentinel after the last row (200 px root margin) adds the next 100. This works the same inside a card's scroll area and in the page. A 2000-entry card added about 380 ms to the notes page on `publish:local` without it, and about 40 ms with it.

**Cancelling a drag** (P7.1)
- Esc during a note drag puts the note back; so does releasing it outside the grid.
- Sortable (bundled by vue-draggable-plus) ends a native drag the same way for `drop` and `dragend`, and puts that event in its events' `originalEvent`. A `dragend` there means the browser cancelled the drag, so `NotesGrid` restores its list from the props and writes no key.
- Touch drags (Sortable's fallback mode) have no Esc.

**Reordering and keys**
- Reordering uses `vue-draggable-plus` with a handle, `animation: 150` and `delayOnTouchOnly`. On drop, the new key is `keyBetween(prev, next)` of the neighbours in the **displayed** list, so reordering inside a group view also moves the note in the global order. The record is updated locally and synced.
- **New notes:**
  - The editor holds a draft until the first non-empty input.
  - It is then inserted with `keyBetween(null, firstKey)` of the unpinned notes, putting it at the top of them, below the pinned ones (P11).
  - Its group is the current group page, if any.
- **`sync/keys.ts`:**
  - `keyBetween()` never throws; on equal or bad neighbours it skips to the next distinct key.
  - `repairTies()` runs after each pull. Within each run of equal keys it keeps the smallest id and re-keys the rest deterministically, so devices converge.
  - Comparisons are always ordinal string comparisons, with the id as tie-break.
- **Sections** (P11): pinned and other notes are ordered apart. A drop passes `keyForDrop` the section's own notes in the global order; pinning or unpinning keeps the key, so a note keeps its place relative to the others it meets; `repairTies` repairs ties within each section only, because a key repeated across them never decides anything.
- **Groups** (P11) use the same keys: a new group goes after the last one (`keyBetween(last, null)`), a drag in Settings uses `keyForDrop` over the live groups, and `repairTies` covers them too.
- **Pull to sync, details** (P11): `VPullToRefresh` looks for its scroll parents once, when it mounts, and only pulls while the first one is at the top. So it wraps the whole content of the notes scroll area, which is `overflow-y: scroll` on touch screens (an element only counts as a scroll parent while it can scroll), and has `min-height: 100%`. It also reacts to mouse drags, so it is disabled unless the pointer is coarse; it is disabled during a note drag (`NotesGrid` reports start and end); and a touch that starts in a card whose content is scrolled down stops there (`touchstart` doesn't propagate), so scrolling that card back up doesn't pull.

### 3.5 Note editor (`NoteEditorDialog`)
**Opening and closing**
- A `v-dialog` (max width 800, fullscreen on mobile) driven by `route.query.note`.
- Close with `router.back()` when we pushed the query, otherwise replace the query.
- On a cold start with `?note=`, first `replace("/")` and then push the query, so Back closes the dialog first.

**Layout**
- Toolbar, in this order (since P7.1):
  - a plain title field;
  - a group select (no group, the existing groups, and "New group…" inline); on phones it sits in the toolbar's extension row;
  - a type menu (Text or Checklist);
  - **Pin** (`mdi-pin-outline`/`mdi-pin`, tooltip Pin or Unpin; P11), once the note is saved, like Delete. The wider gap on wider screens (`me-sm-4`) follows the last of the type menu and Pin;
  - **Delete** (`ConfirmDialog`);
  - **Close**.
- Under the toolbar, the format bar (P12, §3.11): the format buttons (Code since P16), then Preview and Help at the end.
- Body: a `v-textarea auto-grow` for text notes, or `ChecklistEditor` for checklists; in preview, the formatted text or `ChecklistPreview` (P12).

**Focus** (P11)
- New notes of both types start in the title.

| Where | Key | Result |
|---|---|---|
| Title | Tab | Text: the body. Checklist: the first entry; an empty checklist gets its first entry, as with "Add entry". The toolbar buttons are skipped. |
| Title | Shift+Tab | The Close button, so the toolbar stays reachable; from there Shift+Tab goes on as usual. |
| Text body | Shift+Tab | The title. |
| Checklist entry | Tab / Shift+Tab | Indent / unindent (§3.6); Shift+Tab on a root entry goes to the title. |

- Ctrl, Alt and Meta with Tab, and keys of a composition, are left alone.
- The dialog's focus trap (Vuetify's `focusTrap`, a `keydown` listener on the document) ignores `defaultPrevented` and would move the focus again, so a handled Tab also stops propagating.
- The Close button is found by its class (`note-editor__close`) inside the card: a template ref on a button inside `Tooltip`'s activator slot is never set.

**Autosave**
- Every input does a field-level read-modify-write in a Dexie transaction: `localVersion++` and `dirty = 1`. Sync is debounced by 1.5 s.
- Never `put()` an object built from stale component state.

**Empty notes**
- A note is empty when its title is blank and it has blank text or no checklist entry with text.
- A new empty note is discarded on close. An existing note that becomes empty is kept.

**Type conversion** (lossless except item ids and the collapsed flag; rules from P7.1)
- **Checklist → text:** every entry is `indent + marker + its first line`, where the indent is two spaces per depth level and the marker is `[x] ` or `[ ] `. Each further line of a multi-line entry follows as `indent + 4 spaces + line`, so it lines up under the text; empty further lines get the same padding.
- **Text → checklist,** line by line:
  - A line indented at least 4 spaces past the previous entry's own line continues that entry: a newline plus the line without those spaces. This holds even when it starts with a marker.
  - Any other line starts an entry. Its depth is `min(floor(spaces / 2), previous depth + 1, 7)`, and indentation beyond that stays in its text. A leading `[x] ` marks it checked and `[ ] ` unchecked; either is stripped. A line without a marker is unchecked.
  - Text written in the older format (markers only on checked entries) and hand-written lists still convert as before, except that a line indented 4 or more spaces past the previous entry now continues it.
- The limits count entries (2000) and each joined entry's text (2000 characters).
- Formats that run across entries are closed and reopened in each entry (P12, §3.11). Separator entries get no tags, so they stay separators (P13). The lines of code stay in one entry, as typed (P16).

**Remote changes** to the open note are kept in `pendingServer` and merged when the editor closes. If `localVersion` changes from outside (another tab), the editor model reloads.

**Details settled in P6** (§3.3–§3.5)
- **Components:** `NotesView` holds the toolbar, `NotesGrid` and `NoteEditorDialog`; `index.vue` and `groups/[id].vue` only add the page title. `GroupNameDialog` adds and renames groups (Settings and the editor's "New group…"). `ChecklistPreview` is static until P7 makes it interactive; the editor shows it in place of `ChecklistEditor` until then.
- **Dialog routing** (`composables/useNoteDialog.ts`):
  - A new note is `?note=new`, plus `&type=checklist` for a checklist. Its first non-empty input saves it and replaces the query with its id, so Back still closes the dialog.
  - Opening pushes the query with the history state `noteDialog: true`; closing goes back when that state is present and replaces the query otherwise. A page opened with `?note=` (no such state) replaces itself without the query and pushes it again.
  - The editor's `v-dialog` has `close-on-back="false"`: Vuetify's default cancels the Back navigation to close the overlay itself, which fights the route.
- **Editor writes:** each input is a field-level `updateNote`. A change from elsewhere is shown only when no write of the editor is pending and the record's `localVersion` isn't older than the editor's last write; then the fields that differ from what the editor last wrote are taken over.
- **Drop key** (`keyForDrop` in `sync/keys.ts`): the note goes right after its new previous neighbour in the *global* order (or right before its next one when it becomes first), so a move on a group page lands between its displayed neighbours without tying with a note outside the group.
- **Cards** showed at most 10 visible checklist entries with "+N more" until P7.1; now they show every entry and scroll (§3.4).
- **Type conversion** (`utils/noteContent.ts`, `checklistTree.ts`): text → checklist turns every line into an entry, including empty lines, except the continuation lines of multi-line entries (P7.1, see "Type conversion" above). A conversion that would break the server limits (2000 entries, 2000 characters an entry, 100 000 characters of text) is refused with a warning.

### 3.6 Checklist editor (`ChecklistEditor`, `ChecklistRow`)
**Rows**
- The tree `{id, text, checked, collapsed, children}` is rendered as flattened rows (`utils/checklistTree.ts`), skipping the descendants of collapsed entries.
- Each row has:
  - a drag handle (`mdi-drag-vertical`);
  - a collapse chevron, only when the entry has children;
  - a checkbox;
  - a one-row auto-grow textarea, which shows format tags as typed (P12: Enter and Backspace split and join the raw text, tags included);
  - a remove button shown on hover or focus. It deletes the entry with all its descendants, after asking with `ConfirmDialog`. It deletes without asking when the entry has no text (or only whitespace) and no children, or when a modifier key is held, as everywhere.
- An "Add entry" row sits at the end.

**Checking:** toggling an entry sets it and **all its descendants** to the same state. There is no upward propagation.

**Keyboard**
| Input | Behaviour |
|---|---|
| Enter, no Ctrl/Alt/Shift, not composing | Split the entry at the caret: it keeps the text before the selection, and the text after it moves to a new sibling right after the entry's subtree, which gets the focus (caret at its start). Selected text is dropped. At the very start of an entry with text, insert an empty sibling before it instead and leave the caret where it is. |
| Ctrl/Alt/Shift+Enter | Insert a newline at the caret with `setRangeText("\n")`. |
| Backspace at the start of an entry (nothing selected), no Ctrl/Alt/Shift | Merge the entry into the row shown before it (its parent, or the last shown entry of the previous sibling's subtree): append its text to that row's text, remove it, and put the caret where the two texts meet. An empty entry is simply removed. Do nothing when the entry has children, when it is the first row, or when the joined text would be longer than 2000 characters. |
| ArrowUp / ArrowDown on the first / last line | Move focus to the previous / next row. |
| Tab, no Ctrl/Alt/Meta (P11) | Indent: the entry becomes the last child of its previous sibling, which is expanded if collapsed. Nothing happens on a first sibling or past depth 8. |
| Shift+Tab (P11) | Unindent: the entry moves right after its parent, and the siblings after it become its last children, so no row moves on screen (it is expanded when it gets children that way). On a root entry, the focus goes to the title. |

Android keyboards send keyCode 229, so also handle `beforeinput` events of type `insertParagraph` and `insertLineBreak` (Enter) and `deleteContentBackward` (Backspace).

**Drag and drop** (`composables/useTreeDrag.ts`, pointer events, `touch-action: none` on handles)
- On drag start, hide the dragged entry's descendants.
- The target row comes from the pointer's Y position.
- The depth comes from the horizontal offset (24 px per level), clamped to `[next row depth, previous row depth + 1]` and to at most 8.
- An indicator line shows the projected position and indent.
- On drop, move the subtree. It can go under any entry, or out to the root.
- Esc cancels; the list auto-scrolls near the edges.

**Collapse state**
- The chevron toggles the entry's `collapsed` flag, which is saved and synced like any other field. Every device, the cards and the widget show the same state.
- Hiding the dragged entry's descendants during a drag is temporary and doesn't change `collapsed`.
- Typing Enter on a collapsed entry inserts the new sibling after its hidden subtree.
- Dropping an entry under a collapsed entry expands that target.
- Checklist → text conversion drops the flag, as it drops item ids.

**Details settled in P7** (§3.4 "Interactive checklist preview" and §3.6)
- **Components:** `ChecklistEditor` (the rows, "Add entry", focus moves, the entry limit), `ChecklistRow`, and `ChecklistCheckbox` and `ChecklistChevron`, which the editor rows and the card preview share (icon buttons that own their labels; the parent sets their size).
- **Writes:** the editor hands each change to `NoteEditorDialog` as a new tree, which saves it with `setFields`. The card preview writes with `updateNote(id, note => …)`, computed from the stored record.
- **Tree operations** (`utils/checklistTree.ts`): each returns a new tree and leaves its input untouched; an unknown id gives an unchanged copy. `moveItem` refuses a move into the entry's own subtree, after a sibling that isn't there, or one that breaks the depth limit. `mergeItem` returns undefined when it refuses, so the editor knows to leave the caret alone.
- **Rows:**
  - The text is a plain `<textarea>` sized by a hidden copy of its text (a CSS grid `::after`), not `v-textarea`, because up to 2000 rows render. Measured on the production build, `v-textarea` made a 2000-entry list open in about 14 s instead of 1.2 s (a 200-entry one in 0.6 s instead of 0.2 s) and doubled the memory; typing cost the same.
  - A row is one line of text (24 px), spaced like the lines of the text editor: the textarea has no vertical padding and the controls are as tall as the row, at their old widths; the drag handle's icon is small, so neighbouring handles don't run together. Until 2026-12-13 rows were 40 px.
  - Checked entries are struck through and muted, as on the cards.
  - Rows out of view skip layout (`content-visibility: auto`), so typing stays fast in long lists.
- **Keyboard:**
  - Enter splits the entry (`splitItem`). The first part keeps the children, the checked state and the collapse flag; the new part is unchecked. At 2000 entries it shows a warning and changes nothing.
  - ArrowUp and ArrowDown count wrapped lines (`utils/caret.ts` measures a hidden copy of the textarea). The caret lands at the end of the previous entry or the start of the next.
  - Backspace at the start merges (`mergeItem`). The row it merges into keeps its checked state, collapse flag and children, also when it is a collapsed entry whose children are hidden.
- **Tab and Shift+Tab** (P11): `indentItem` and `outdentItem` return undefined when there is nothing to do. The shown rows keep their order, so the textarea keeps the focus and the selection; the editor restores both if it lost them.
- **Remove button:** `removeItem` deletes the whole subtree. One `ConfirmDialog` in `ChecklistEditor` serves every row, so the rows don't each carry a dialog; when the entry has descendants, it says how many go too. The focus is left alone.
- **Drag:**
  - It starts after 4 px of movement, so a click on the handle does nothing.
  - The rows stay in place and the dragged one fades; the indicator starts at the projected depth's indent.
  - A drop right below a collapsed entry, one level deeper, makes the entry its first child (where the indicator showed it).
  - Where the dragged subtree can't fit within the depth limit, there is no indicator and the drop does nothing.
  - Esc is caught before the dialog sees it, so it cancels the drag without closing the dialog.
- **Card preview:** the controls are 24 px tall, one line of text (§3.4); they are 28 px wide with a fine pointer and 40 px wide with a coarse pointer (touch). Until 2026-12-13 they were 28 px and 40 px squares. Until P7.1 a card showed 10 entries (7 on touch); now it shows all of them (§3.4). Only when a shown entry has children do all its rows keep room for a chevron.

### 3.7 Local store and sync engine
**Database:** Dexie, one database per user (`notes-<userId>`).
- `notes: "id, dirty, groupId"`
- `groups: "id, dirty"`
- `meta: "key"` (cursor, lastSyncAt)

**Record fields:** the entity fields plus `deleted`, `dirty`, `localVersion`, `serverRevision|null`, `base|null`, `sent {localVersion, payload, unconfirmed}|null`, `pendingServer|null` and `syncError|null`.

**Engine** (`sync/engine.ts`)
- Single-flight within a tab, plus `navigator.locks.request("notes-sync-<userId>")` across tabs.
- **Triggers:**
  - login or startup;
  - the `online` event;
  - the page becoming visible, or focus;
  - 1.5 s after a local edit;
  - every 60 s while visible and online;
  - the bridge's `syncNow`.
- **Steps:**
  1. **Push** dirty groups, then dirty notes, in batches of at most 200. Persist `sent` before sending.
  2. **Apply the results** in one read-write transaction; never await the network inside a Dexie transaction.
     - Always set `base = server` and `serverRevision`.
     - If `localVersion === sent.localVersion`, take the server fields and clear `dirty`.
     - Otherwise, `merge(sent.payload, local, server)` and keep the record dirty.
     - **Echo detection:** a Conflict whose server fields equal `sent.payload` is treated as Applied. This happens when a response was lost.
     - Each record gets at most 3 merge attempts per run.
  3. **Pull** since the cursor.
     - On a full pull, drop non-dirty records that aren't in the response; dirty records are pushed later.
     - Notes open in the editor go to `pendingServer`.
  4. `repairTies()`.
  5. Save the cursor.
  6. Publish the widget snapshot (when running in the app).
- **Local group delete:** clear `groupId` in the local fields **and** in `base` of the affected notes, without marking them dirty.
- **Errors:**
  - Network errors, 5xx and 429 back off (2 s up to 5 min) and never log out.
  - 401 goes to login and keeps the DB.
  - `Rejected` sets `syncError` and is not retried until the next local edit.
- **Logout:** try one last sync, warn if changes are still unsynced, then delete the DB and the session store and tell the native side to clear the device token and widgets.

**Details settled in P11**
- Dexie `version(2)` (the stores are unchanged) fills the new fields into every record and into each of its field sets (`base`, `sent.payload`, `sent.unconfirmed`, `pendingServer`): `pinned: false` on notes, `hiddenFromHome: false` on groups, and group keys in the alphabetical order the menu used until then (the same collator, then the ordinal name, then the id). It also deletes the cursor: the server didn't raise the revisions of its rows when the migration added the columns, so only a full pull brings the server's own group keys.
- `addNote` keys a new note before the first **unpinned** note, so it lands at the top of the normal notes, under the pinned ones. `addGroup` keys a new group after the last one. `renameGroup` became `editGroup(db, id, changes)` for the name, the key and `hiddenFromHome`.
- `repairTies()` also repairs group keys. Notes are repaired per section (pinned and other notes apart), because the two sections are ordered separately and a key may repeat across them; re-keying such a pair would only push needless changes.

### 3.8 Merge rules (`sync/merge.ts` and friends; pure functions covered by vitest)
**Shortcuts:** if local equals server, keep it; if local equals base, take server; if server equals base, take local.

**Deleted on both sides:** when the local record and the server entity are both deleted, the delete is done: take the server tombstone and clear `dirty`, without another push. This also covers a Conflict, which the server returns for a delete of a tombstone with an outdated base revision.

**Field rules**
| Field | Rule |
|---|---|
| Title, checklist entry text, `groupId`, `sortKey`, `pinned`, `checked`, `collapsed`; a group's name, `sortKey` and `hiddenFromHome` | The local value wins if it changed relative to base; otherwise take the server value. |
| Plain text | `node-diff3` `diff3Merge(localLines, baseLines, serverLines, { excludeFalseConflicts: true })` on arrays split by newline. Any conflict block → conflict copy. |
| Type | If one side changed the type while the other changed the content → conflict copy. |

**Checklists**
- Flatten to `id → {parentId, prevSiblingId, text, checked}`.
- Per-field rules as above. Additions from both sides are kept.
- Edit beats delete. An orphan reattaches to its nearest surviving ancestor, or to the root.
- Order: start from the server's sibling order, then re-insert locally moved or added entries after their local previous sibling, in local pre-order.
- A move that would create a cycle falls back to the server parent.
- Re-check the depth and size limits at the end.

**Conflict copy**
- A new UUIDv7 with `baseRevision: null`.
- Title gets the suffix " (conflict copy)", or " (ütköző másolat)" in Hungarian.
- Its key is placed right after the original.
- The original takes the server version, in the same Dexie transaction.

**Details settled in P5**
- **Records:**
  - `dirty` is `0 | 1`, because IndexedDB can't index booleans. `base` holds the synced fields only (`GroupFields`, `NoteFields` in `sync/merge.ts`), not the whole server entity.
  - `sent.unconfirmed` keeps up to 5 earlier payloads whose response never arrived; the server may hold any of them, so echo detection compares the server version with all of them.
  - A record the server never had is deleted at once when deleted locally. Other local deletes become tombstones (`deleted`, `groupId: null`, title `""`, no content) until the server confirms them; a confirmed tombstone is dropped, so the local DB keeps no tombstones.
  - Local edits go through the helpers in `db/database.ts` (`addNote`, `editNote`, `removeNote`, `addGroup`, `renameGroup`, `removeGroup`), each one read-write transaction that raises `localVersion`, sets `dirty` and clears `syncError`. A new note gets the key before the first note (top of the grid). `stores/notes` wraps them and schedules a sync.
- **Engine runs:**
  - A run is up to 5 passes of push and pull; it ends when nothing is left to push. A record is pushed at most once plus 3 times after merges per run; then it waits for the next run.
  - Push batches hold at most 200 changes and about 4 000 000 JSON characters; a single larger change goes alone. Records with `syncError` or `pendingServer` aren't pushed.
  - A Rejected change sets `syncError` only if the record wasn't edited after it was sent; a newer version is pushed normally. An Applied delete without an entity drops the record.
  - An Applied result merges the current record against the sent payload, so only the edits made since the push stay dirty.
  - When a group is brought back by the server (deleted locally, live on the server: edit beats delete), the next pull is a full pull, because the local delete had taken notes out of the group that the server still holds in it.
  - On a full pull, a record that is no longer on the server and is open in the editor gets the tombstone as `pendingServer` instead of being dropped.
  - Pulled records with a revision the record already has are skipped, except on a full pull of a non-dirty record.
  - Ties repaired after a pull are pushed in the same run.
- **Hold and release:** `syncStore.hold(id)` when the editor opens a note and `release(id)` when it closes. Server versions of a held note wait in `pendingServer` (unless they are echoes of its own pushes); release merges them in one transaction and schedules a sync.
- **Triggers:** start (login or a stored session), the `online` event (also clears the back-off), focus and `visibilitychange` while visible, 1.5 s after the last local edit, every 60 s while visible, and the sync status button or "Sync now" (also clear the back-off). While a back-off retry is pending, edits and visibility don't start a run.
- **Errors:**
  - A failure without a response sets status `offline`; any other `ApiError` sets `error` with its code. Back-off doubles from 2 s to 5 min. Non-`ApiError` failures are also logged to the console.
  - A 401 stops the engine; the API interceptor already went to login, and the local DB is kept. `App.vue` stops sync when the session store is cleared and starts it again for the next user.
  - `navigator.onLine === false` skips the run with status `offline`.
- **Keys** (`sync/keys.ts`):
  - Keys are compared ordinally, then by id. `isValidKey` accepts what the server accepts and what `fractional-indexing` can extend.
  - `keyBetween(prev, next, following)` never throws: an invalid `prev` counts as the start, and a `next` equal to `prev` or invalid is skipped for the first usable key in `following`.
  - `repairTies` keeps the first key of each run of equal keys (smallest id) and re-keys the rest between their neighbours; it also replaces invalid keys. Every client computes the same result, so the repaired keys converge.
- **Merge:**
  - A tombstone base counts as no base: local wins every field, and text merges against an empty base.
  - The type rule: when both sides changed the content and the types differ (or the local side changed the type), it is a conflict.
  - `node-diff3` treats edits of adjacent lines as a conflict, like GNU diff3. Edits separated by an unchanged line merge.
  - Checklists flatten to `id → {parentId, pre-order index, text, checked, collapsed}`. An entry is "edited" when one of those three fields changed. An entry deleted on one side and edited on the other is kept, and so are its surviving children.
  - An entry counts as locally moved when its parent changed or its order among siblings that stayed changed (it is outside the longest increasing run of base positions).
  - Entries deeper than 8 levels move up to become siblings after their depth-8 ancestor. More than 2000 entries after merging is a conflict.
  - Groups: edit beats delete; the name follows the field rule (since P11 also the key and `hiddenFromHome`).
  - The conflict copy keeps the local version. Its title is cut so the suffix fits in 500 characters; an empty title becomes the suffix without its leading space. Its key goes between the original and the next live note. Since P11 the copy keeps the local `pinned`, and "the next live note" is the next one of the copy's own section (pinned or not).
- **UI added in P5:**
  - `SyncStatus` (first in the app bar's append slot): syncing, offline with the pending count, error, rejected count, pending count, or synced. Clicking it syncs now.
  - Settings **Sync** card (`#sync`, `SettingsSync.vue`): waiting count, rejected count (only when there are some), last synced, "Sync now". P8 added the `storage.persist` status and its "Ask to keep" button (§3.10), P15 the space used.
  - Logout runs a final sync. If changes are still unsynced, a dialog offers Cancel or "Log out anyway"; logging out deletes the local DB.
  - The login page starts sync for the new user before redirecting.
- **API client:** `ApiError` moved to `services/apiError.ts` (re-exported from `api.ts`) so the engine and its tests don't import axios. Background requests also stay silent on 5xx and 429.
- **Not in P5:** the widget snapshot (step 6) comes with P10 and the native logout calls with P9.

### 3.9 API client (`services/api.ts`)
- One axios instance with `baseURL: "/api"` and the `X-Notes-Client: <PROTOCOL_VERSION>` header. `PROTOCOL_VERSION` is 2 since P11 (§2.7 "Details settled in P11"), so a cached 1.0 page gets 426 and updates.
- Wrapped as hand-written `useApi()` groups: `authApi`, `accountApi`, `syncApi`, `adminApi`, `infoApi`.
- **Error interceptor:**
  - `ErrorResponse.code` → a localized alert (`errors.<code>`).
  - 401 → clear the session store and go to `/login?redirect=`. This doesn't apply on `/login` itself, or to `Auth/Me` while offline.
  - 403 `ReauthenticationRequired` → `ReauthDialog`, then retry once.
  - 426 → update the service worker and reload.
  - Network errors, 5xx and 429 don't raise alerts for background requests (`background: true` in the axios config: the startup `Auth/Me`, `Info`, sync); the sync engine shows offline or error status. A user action that fails for lack of a network shows `errors.network`.
- **Startup:** if online, `Auth/Me` refreshes the cached identity; if offline, the persisted identity is used.

**Details settled in P3**
- Every failed request rejects with `ApiError { status?, code? }` after it was reported (alert, password prompt or login redirect), so callers only stop. `main.ts` keeps `ApiError` out of the Vue error handler and the `unhandledrejection` log.
- Client-only error strings: `errors.unknown` (no code, or a code without a string) and `errors.network`. `errors.TooManyFailedLogins` takes `{minutes}` from `Retry-After`.
- 401 `InvalidCredentials` is a wrong login, not an ended session, so it only shows the alert. Any other 401 clears the session store once, shows `errors.Unauthorized` as a warning and replaces the route with `/login?redirect=<current path>`.
- `services/reauth.ts` holds the pending password prompt; concurrent 403 `ReauthenticationRequired` responses share one `ReauthDialog`. Cancel rejects the original request without an alert or logout.
- 426 in P3: at most one reload a minute (a `sessionStorage` timestamp), after `registration.update()` when a service worker exists; within the minute it shows `errors.ClientOutdated`. P8 completes this with the service worker flow (§3.10 "Details settled in P8").
- The login page sent `kind: "Web"` until P9, which made it send `kind: "App"` and the device name when the bridge is present (§4.6 "Details settled in P9").
- `PasswordField` (eye toggle, optional 8–256 rule and "must match") and `UserNameField` (`autocomplete="username"`, optional 1–64 rule) are shared by the login page, Settings, `ReauthDialog` and the admin dialogs. Forms that hold a password include a hidden username input for password managers.
- Forms are cleared by bumping their `:key`, because Vuetify validates asynchronously and clearing the fields re-shows the "required" errors.
- The Sessions list names a session by its device name, else by its user agent ("Firefox · Windows", `utils/userAgent.ts`), else by its kind. Child device sessions are listed under their app session. Changing the password reloads the list.

### 3.10 PWA
**`VitePWA` options**
- `strategies: generateSW`, `registerType: "prompt"`, `devOptions.enabled: false`.
- Manifest: name and short name "Notes", `theme_color` = primary, `display: standalone`, icons 192, 512 and maskable.
- Workbox:
  - `globPatterns` for js, css, html, ico, png, svg and woff2;
  - `globIgnores` for the Roboto cyrillic, greek and vietnamese subsets (Hungarian needs latin and latin-ext);
  - `navigateFallback: "index.html"`;
  - `navigateFallbackDenylist: [/^\/api\//, /^\/scalar/, /^\/openapi/]`;
  - `cleanupOutdatedCaches: true`;
  - **no runtime caching of `/api`**.

**Behaviour**
- `ReloadPrompt` shows a persistent "New version, reload" alert. Reloading is safe because edits are already in IndexedDB.
- Call `registration.update()` when the page becomes visible and once an hour.
- Call `navigator.storage.persist()` after login and show the result in Settings.
- The service worker is off in dev. Test offline behaviour with `bun run publish:local` and the API on http://localhost:9851.

**Details settled in P8**
- `vite-plugin-pwa` 2.0.0 works with Vite 8's Rolldown build (its peer range includes Vite 8). Its `closeBundle` runs workbox-build for about 4 s, so `build.rolldownOptions.checks.bundlerTimings` is off; Rolldown would report it on every build.
- More `VitePWA` options: `injectRegister: false` (`services/pwa.ts` registers through `virtual:pwa-register`), `includeManifestIcons: false` (the `png` glob already precaches the icons; otherwise they are listed twice), `start_url` and `scope` `/`, `background_color` white. `env.d.ts` references `vite-plugin-pwa/vanillajs` for the module's types; in dev and in vitest the module is a no-op stub.
- The precache holds the shell, every lazy chunk, the MDI `woff2`, the latin, latin-ext, math and symbols Roboto subsets, the icons and the manifest: 39 entries, about 2.1 MB. The math and symbols subsets (about 94 kB) stay, because notes may contain arrows and similar characters.
- Icons in `public/`, rendered from `favicon.svg`: `pwa-192x192.png` and `pwa-512x512.png` as a rounded square (`purpose` any), and `maskable-icon-512x512.png`, full bleed with the glyph scaled to 0.85 so it stays inside the 80% safe circle.
- `services/pwa.ts`:
  - `startServiceWorker()` (from `main.ts`) registers with `immediate: true` and calls `registration.update()` on `visibilitychange` to visible and every hour, skipping it while offline or while a new worker is installing.
  - `needRefresh` drives `ReloadPrompt`, a `v-snackbar` with `timeout: -1` and a Reload button. `applyUpdate()` sends `SKIP_WAITING`; the page reloads when the new worker takes control.
  - There is no `clientsClaim`, so on the very first visit the page isn't controlled until the next load. An offline reload still works then, because the registration is active.
- 426 (completing §3.9): `updateOutdatedClient()` runs `registration.update()` and, when a new worker is installing or waiting, applies it as soon as it is installed, without the prompt. Without a controlling worker (dev, unsupported browsers) the P3 rule stays: a plain reload at most once a minute. When neither helps, `errors.ClientOutdated` is shown once per page load, because error alerts don't time out and background syncs keep getting 426.
- `services/storage.ts`: the login page calls `navigator.storage.persist()` without awaiting it (Firefox asks the user; Chrome decides by itself and says no to a site that isn't installed or used often). The Settings Sync card shows "Local copy of the notes" ("Storage on this device" before P15) as persistent, may be deleted when space runs low, or unsupported (outside secure contexts), with an "Ask to keep" button in the card actions while it isn't persistent. That button is also the way in for users who logged in before P8.
- P15 added "Space used on this device" above it: `navigator.storage.estimate().usage` (the local database and the cached app), read when the card opens and shown in kB, MB or GB of 1000, as the device's own storage settings count. The Android app hides "Ask to keep": its WebView answers both `persisted()` and `persist()` with false.

### 3.11 Text formatting (P12, P13, P16)
**Syntax**
- Formats are tags in a text note's text and in checklist entry texts: an opening tag `${name}` or `${name:value}` (`=` works too) and a closing tag `${/name}`. The tags are ordinary text, so the server, the database, the sync protocol and the merge code are unchanged.

| Short | Full | Value | Effect |
|---|---|---|---|
| `c` | `color` | a colour name | text colour |
| `b` | `bold` | – | bold |
| `i` | `italic` | – | italic |
| `u` | `underline` | – | underline |
| `s` | `size` | `0`–`4` | 0.8×, 1× (normal), 1.25×, 1.5×, 2× |
| `pow` | `power` | – | superscript: 0.75× and raised |
| `sub` | `subscript` | – | subscript: 0.75× and lowered |
| `code` | `code` | – | code, shown as typed (P16, below) |

- Only the short and the full spelling work, and either closes either (`${color:red}…${/c}`). Names and colour values ignore case, because phone keyboards capitalise.
- **Colours:** red, orange, yellow, green, teal, blue, purple, pink, brown and grey, each with a shade for the light theme and one for the dark theme (the tables in `textFormat.ts` and `TextFormat.cs`). Their contrast on the cards is at least 4.5:1 in both themes, except orange on light (3.8:1). Yellow's light shade is a mustard (#8D6E00), because no Material yellow reads on white. There is no white or black.
- A closing tag closes the latest open tag of its own command. So tags of different commands may overlap, and the same command nests: `${c:red}a${c:blue}b${/c}c${/c}` makes a and c red and b blue. The innermost colour and size win, sizes don't compound, and nested scripts do (each one is 0.75× again).
- Tags may span lines.
- **Shown as typed:** a tag without its partner, an unknown name, a missing, extra or invalid value (`${b:1}`, `${s:7}`, `${c:white}`), spaces inside the braces, and a closing tag with a value. There is no escape: a pair of tags is always a format.
- Titles are never formatted.

**Separators** (P13, added after 1.2.0)
- A line of three or more hyphens and nothing else (`---`, `----------`) is a separator: outside the editor it is drawn as a line across the note, and the editor shows the hyphens as typed. A checklist entry like that is a separator entry.
- The line counts as typed: spaces around the hyphens, other characters, or a tag on the line (`${b}---${/b}`, even an empty pair) make it text. Only `\n` ends a line, so `---\r` is text. A separator inside a format (`${b}a\n---\nb${/b}`) is still a separator, and the format goes on after it.
- Its colour is the theme's text colour at 38% (#61000000 on light, #61FFFFFF on dark), lighter than the text and darker than the card borders and the widgets' dividers (12%), so it doesn't look like the end of the note. It is 1 px (1 dp) thick.

**Code** (P16, added after P15, in the same release)
- `${code}…${/code}` shows its text as typed, in a font whose characters are all equally wide (`ui-monospace, "Cascadia Mono", "Roboto Mono", Consolas, monospace`, 0.875×), on a tint of the theme's text colour at 6%. It has one spelling and takes no value.
- Code is raw: an opening code tag pairs with the next closing one, and every tag and separator line between them is text. So code doesn't nest, the first `${/code}` ends it, a closing tag inside code closes nothing outside it, and an opening code tag without a closing one stays as typed. Formats around code still apply to it (`${b}${code}x${/code}${/b}` is bold code).
- **Block:** the opening tag alone on its line and followed by a line break, and the closing tag alone on its line after a line break. The line breaks inside the tags go with the tags, so the block's text is the lines between them, and an empty block disappears. Anything else is **inline code**, including a pair with only one line break between its tags.
- A block is a box as wide as the text, with a thin border and a **Copy** button at its top right, which copies the block's text and shows a tick for 1.5 s. Long lines wrap on the cards and scroll sideways in the editor's preview. Inline code has the tint and rounded corners, and no box or button.

**Parsers**
- `utils/textFormat.ts` (`parseFormatted`, `findFormatPairs`, `isSeparatorLine`) and `Notes.Droid/Formatting/TextFormat.cs` (`Parse`, `Strip`, `SplitLines`, `IsSeparator`) work the same way:
  1. Find the tags with one regex.
  2. Pair them with a stack per command; unpaired tags stay text. An opening code tag instead pairs with the next closing code tag, and the tags between them are skipped (P16); the pair is a block (`block`) when its tags are alone on their lines.
  3. Find the separator lines by splitting at `\n` (no multiline regex, whose line ends differ between JavaScript and .NET), and drop those inside code.
  4. Sweep the text with the active values into flat runs, and merge neighbours with the same style. A separator line holds no tag, so it lies inside one stretch of text between tags; it becomes a run of its own (`separator: true`, its hyphens as the text, no style) that never merges. The line breaks around it stay in the neighbouring runs. A code run has `code: "inline"` or `"block"`; a block's tags take the line breaks inside the block with them, and blocks never merge.
- Both match names with `[A-Za-z]` and sizes with `[0-4]`, so the Unicode rules of JavaScript and .NET regexes can't make them differ.
- Both are held to `utils/textFormat.cases.json` (input → runs, and the colour and size tables). vitest reads it; `Notes.API.Tests` compiles `TextFormat.cs` in as a linked file (a net11.0 project can't reference the Android one) and copies the JSON to its output. Add cases there, not to either test.

**Display**
- `FormattedText` renders the runs as spans (`v-text`, never `v-html`). The colour comes from `useTheme`, sizes are `em`, and a script is `position: relative` with a `top` offset (power −0.4, subscript +0.2 of the surrounding size), so it doesn't make its line taller.
- On the cards it shows text notes and entry texts. `ChecklistPreview` uses it only for entries that contain `${` or `---` (`hasFormatting`), so plain entries cost nothing more. Coloured text in a ticked entry is drawn at the muted opacity.
- Formats in all 2000 entries of a card added about 10 ms to the notes page on `publish:local`.
- A separator run is an `inline-block` span, 100% wide with a top border, `vertical-align: middle`. The line breaks around it are text, so it fills one line of its own, as its hyphens do in the editor. The colour is the global `.format-separator` class (`styles/site.css`).
- `ChecklistPreview` draws a separator entry as only its line: no checkbox, from its depth's indentation (after its chevron, if it has children) to the end of the row, centred in a row as tall as the others. It can't be ticked on the card, and a ticked one looks the same. An entry with a separator among other lines keeps its checkbox, and its text grows to the row's width so the line spans it.
- Code (P16): inline code is a span with `box-decoration-break: clone`, so its tint goes on over a line break. A block is `CodeBlock`, an `inline-block` 100% wide like a separator, so it takes lines of its own; its lines are `pre-wrap`. The Copy button uses VueUse's `useClipboard` with its `execCommand` fallback (plain http on a LAN address has no Clipboard API) and `click.stop`, so it neither opens the note nor ticks the entry. An entry with a block grows to the row's width (`hasCodeBlock`). The tint is the global `.format-code` class.

**Editor** (`NoteFormatBar`, `FormatHelpDialog`)
- A format bar under the toolbar, for both note types: Bold, Italic, Underline, Colour (a menu of swatches with their names), Size (a menu of 0–4, each at its size), Superscript, Subscript and Code (`mdi-code-braces`, P16), then Preview and Help at the end. The buttons are compact, have tooltips and use `mousedown.prevent`, so the textarea keeps the focus and the phone keyboard stays open.
- **Target:** the body textarea that last had the focus (a `focusin` listener on the body: the text note's or a checklist row's), otherwise the text note's textarea.
- **Toggling** (`utils/formatEdit.ts`, `toggleFormat`):
  - It wraps the selection in the short tags and keeps the selection on the text inside them. With no selection it inserts an empty pair with the caret between the tags.
  - A selection that a pair of that command already wraps exactly (its tags just outside the selection, or at its edges) is unwrapped.
  - A colour or size with a different value only replaces the opening tag.
  - Code (P16): a selection inside a code pair's text, or exactly the pair, takes the tags away (a block's line breaks inside its tags too). A selection of whole lines (from a line's start to a line's end, or an empty line; a selected final line break stays after the block) becomes a block, with the tags on lines of their own. Anything else becomes inline code.
  - A selection that starts or ends inside code gets no format, and the Code button does nothing across the edge of other code: the tags would be text there (`toggleFormat` returns `undefined`).
- **Writing:** `applyEdit` uses `execCommand("insertText")` (or `"delete"`), so Ctrl+Z undoes it and its `input` event saves the change the usual way. It falls back to `setRangeText` plus an `input` event. A change that would pass the limit (100 000 characters for text, 2000 for an entry) shows a warning and does nothing.
- **Preview** (eye ↔ pencil): a text note shows `FormattedText`, and a checklist shows `ChecklistPreview`, where ticking and collapsing work as on the cards. The format buttons are disabled, and Tab from the title moves on as usual. The editor always opens in edit mode.
- **Help:** every command with both spellings and a rendered example, the colours, the sizes, the separator (P13, its hyphens beside the drawn line), code (P16, a typed block above the drawn one) and the rules, in English and Hungarian. The table has two columns (the example sits under the name), so it fits a phone. The tags are built in the script, never in i18n messages, because vue-i18n reads braces as placeholders.

**Text → checklist** (`textToChecklist`): a pair that is open across the end of an entry is closed at that end and reopened at the start of the next entry, with its original opening tag. Closing tags go in reverse order, so every entry is balanced. Empty entries and separator entries are left alone (tags would make a separator text), and unpaired tags stay as typed. If balancing makes an entry longer than 2000 characters, the conversion is refused. A line that starts inside code (after an opening code tag, up to its closing tag's line) continues the entry as typed, so a code block stays one entry (P16); checklist → text writes such lines without the continuation indent, so they read back unchanged.

---

## 4. Android app (`Notes.Droid`)

### 4.1 Project
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0-android</TargetFramework>
    <SupportedOSPlatformVersion>35</SupportedOSPlatformVersion>
    <OutputType>Exe</OutputType>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <RootNamespace>Notes.Droid</RootNamespace>
    <ApplicationId>link.pegoth.notes</ApplicationId>   <!-- permanent: never change after the first install -->
    <ApplicationVersion>1</ApplicationVersion>
    <ApplicationDisplayVersion>1.0.0</ApplicationDisplayVersion>
    <NotesServerUrl Condition="'$(NotesServerUrl)'=='' And '$(Configuration)'=='Debug'">http://localhost:9853</NotesServerUrl>
    <NotesServerUrl Condition="'$(NotesServerUrl)'==''">https://notes.pegoth.link</NotesServerUrl>
  </PropertyGroup>
  <PropertyGroup Condition="'$(Configuration)'=='Release'">
    <AndroidPackageFormats>apk</AndroidPackageFormats>
  </PropertyGroup>
  <ItemGroup>
    <AssemblyMetadata Include="NotesServerUrl" Value="$(NotesServerUrl)" />
    <PackageReference Include="Xamarin.AndroidX.WebKit" Version="1.18.0" />
  </ItemGroup>
</Project>
```
**Build and runtime**
- `Xamarin.AndroidX.WebKit` is the only package; everything else is platform API (`Activity`, `OnBackInvokedDispatcher`, `JobScheduler`, `AppWidgetManager`). If the build still reports duplicate classes or NU1608, add the conflicting transitive AndroidX package explicitly at its highest version.
- No AppCompat. The theme is a custom `AppTheme` with parent `@android:style/Theme.DeviceDefault.DayNight`, `android:windowActionBar=false` and `android:windowNoTitle=true`.
- .NET 11 Android runs on CoreCLR and trims Release builds, so the cache and bridge DTOs use a System.Text.Json source-generated `JsonSerializerContext`.
- Use the default native HTTP handler.

**Manifest**
- On `<application>`: `allowBackup="false"`, `networkSecurityConfig` (cleartext only for `localhost` and `127.0.0.1`), `enableOnBackInvokedCallback="true"`, and an adaptive icon.
- Permissions: `INTERNET`. P10 adds `RECEIVE_BOOT_COMPLETED`, which persisted jobs need to survive a reboot. `ACCESS_LOCAL_NETWORK` is requested at runtime for a server on the local network (§4.2 "Details settled in P9", "Local network"). P14 adds `REQUEST_INSTALL_PACKAGES` for the self-update (§4.7), which the user allows once in the system settings ("Install unknown apps"), and the normal permission `UPDATE_PACKAGES_WITHOUT_USER_ACTION`, without which Android always asks before an update.
- Every activity, provider and service gets an explicit Java `Name` under `link.pegoth.notes.*`, because placed widgets and scheduled jobs store class names. Examples: `link.pegoth.notes.widget.AllNotesWidget`, `link.pegoth.notes.work.WidgetRefreshJob`.

**Strings:** `Resources/values/strings.xml` and `values-hu/strings.xml`. The app label is `@string/app_name` ("Notes" / "Jegyzetek"), so there is no `ApplicationTitle`.

**Folders**
- `MainActivity.cs`, `SettingsActivity.cs`, `AppSettings.cs`
- `Bridge/`
- `Widgets/` (three providers, two configure activities, `WidgetRenderer`, `WidgetCache`, `WidgetModels`)
- `Work/` (`WidgetRefreshJob`, `WidgetScheduler`)
- `Update/` (P14, §4.7: `UpdateSelection`, `UpdateChecker`, `UpdateInstaller`, `InstallResultReceiver`, `UpdateFlow`)
- `Resources/`, `Properties/AndroidManifest.xml`

### 4.2 `MainActivity` (WebView host)
**Activity setup**
- A plain platform `Activity` (no AndroidX), with `MainLauncher`, `Exported=true` and `LaunchMode=SingleTask`.
- `ConfigurationChanges` covers orientation, screen size, UI mode, keyboard, density, locale and layout direction, so neither a theme nor a language change recreates the WebView.
- `WindowSoftInputMode=AdjustResize`.

**Layout and navigation**
- The WebView fills the root view, which is padded by the system-bar, display-cutout **and IME** insets. The app is edge-to-edge, so without this the keyboard covers the editor.
- JavaScript and DOM storage are enabled, and service workers are allowed.
- Same-origin navigation stays inside the WebView; other links open in the browser.
- A main-frame load error shows a native error view with Retry and Settings.

**Back** (predictive back; the current target no longer delivers `OnBackPressed`)
- An `IOnBackInvokedCallback` calls `webView.GoBack()`. It is registered on `OnBackInvokedDispatcher` (`PriorityDefault`) only while `webView.CanGoBack()` is true.
- The registration is updated in `WebViewClient.DoUpdateVisitedHistory`, which also fires for the SPA's `pushState` (closing the dialog is a history step).
- When nothing is registered, the system handles Back itself and shows the back-to-home animation.

**Cookies:** `CookieManager` accepts cookies, and `Flush()` is called in `OnPause` and after the SPA reports a login.

**Intents and lifecycle**
- Widget intents carry a `noteId` or `groupId` extra.
  - If the page is loaded, forward it over the bridge as `openNote`/`openGroup`.
  - Otherwise load `/?note=<id>` or `/groups/<id>`.
  - If the note isn't local yet, the SPA syncs first, then opens it or shows an alert.
- `OnResume` sends `syncNow` over the bridge.

**Debug builds:** `WebView.SetWebContentsDebuggingEnabled(true)` and console messages forwarded to logcat.

**Server URL**
- Read from `AppSettings` (private SharedPreferences), defaulting to the `NotesServerUrl` assembly metadata.
- `SettingsActivity` is a native form: URL plus Save, validated with `GET /api/Info`.
- Changing the URL clears the device token (P10 also clears the widget cache), then reloads.

### 4.3 JS bridge
**Native side**
- `WebViewCompat.AddWebMessageListener(webView, "NotesNative", { serverOrigin }, listener)`.
- It is gated on `WebViewFeature.IsFeatureSupported(WebViewFeature.WebMessageListener)` and registered before `LoadUrl`.
- Re-register it when the server URL changes.
- Keep the `JavaScriptReplyProxy` from the latest `hello` (each page load gets a new one).
- Do file I/O off the UI thread.

**Messages** (JSON)
- JS → native:
  - `hello`
  - `snapshot {data: WidgetResponse shape, pending}`
  - `setDeviceToken {sessionId, token}` / `clearDeviceToken`
  - `theme {dark}`
  - `locale {locale}`
  - `setWidgetRefresh {minutes}`
  - `loggedIn`
  - `openNativeSettings`
  - `noteDialog {open}` (P10)
- Native → JS:
  - `hello {appVersion, deviceName, hasDeviceToken, widgetRefreshMinutes}`
  - `openNote {id}` / `openGroup {id}`
  - `deviceTokenInvalid`
  - `syncNow`
  - `back` (P10)

**In P9:** `hello`, `theme`, `locale`, `setWidgetRefresh`, `loggedIn`, `clearDeviceToken` and `openNativeSettings` one way, and `hello` and `syncNow` the other. P10 adds `snapshot`, `setDeviceToken`, `openNote`/`openGroup` (with the widget intents), `deviceTokenInvalid`, and `noteDialog`/`back` (see "Details settled in P10").

**SPA side** (`services/native.ts`)
- Detects `window.NotesNative`.
- Sends a snapshot 1 s after each change (debounced), built from local data in the same shape as `WidgetResponse`, plus `pending` = unsynced count > 0.
- If `hasDeviceToken` is false or the token is invalid, calls `POST /api/Account/DeviceSession` and sends the result.
- Sends `theme` and `locale` whenever they change.

### 4.4 Widgets
**Providers**
- Three providers: `AllNotesWidget`, `GroupWidget` and `SingleNoteWidget`, sharing `NotesWidgetProviderBase`.
- Each provider declares:
  - `[BroadcastReceiver(Name = "link.pegoth.notes.widget.X", Exported = true, Label = "@string/…")]`;
  - an `ActionAppwidgetUpdate` filter;
  - `MetaData` that points to its `@xml/widget_*_info`.

**Provider XML attributes**
- `minWidth="180dp"`, `minHeight="110dp"`, `minResizeWidth="110dp"`, `minResizeHeight="80dp"`.
- `targetCellWidth="3"`, `targetCellHeight="3"`.
- `resizeMode="horizontal|vertical"`, `updatePeriodMillis="0"`, `widgetCategory="home_screen"`.
- `initialLayout`, `previewLayout` and `description`.
- Group and Single also set `configure="link.pegoth.notes.widget.…ConfigureActivity"` and `widgetFeatures="reconfigurable"`.

**Layout**
- A header with the title and a refresh `ImageButton`; tapping the header opens the list, group or note.
- A `ListView` filled through `SetRemoteAdapter(id, RemoteCollectionItems)`, so it scrolls.
  - Use a fixed view type count and `SetHasStableIds(true)`.
- An empty-state `TextView`.

**Content caps**
- All and Group show note cards (title plus up to 15 lines or 600 characters), at most 100 notes, then a "more in app" footer.
- Single shows one row per text line or checklist entry, at most 500.

**Rendering**
- Checklists: "☐ " or "☑ " per entry, `LeadingMarginSpan.Standard(depth × 16dp)`, and `StrikethroughSpan` plus a muted colour for checked entries.
  - An entry's wrapped lines and further paragraphs start under its text, as in the app (P15): the first paragraph gets `LeadingMarginSpan.Standard(depth × 16dp, depth × 16dp + the box's width)` and the rest `LeadingMarginSpan.Standard(depth × 16dp + the box's width)`. The box ("☐ ", with "▸ " when collapsed) is measured at `@dimen/widget_text_size`, the size of the cards' and rows' text, and drawn with a `TypefaceSpan("sans-serif")`, so the launcher's own default font can't make it wider than measured.
- Collapse state follows the note's synced `collapsed` flags.
  - The descendants of a collapsed entry are not shown.
  - The collapsed entry gets a "▸ " marker and its hidden-entry count, for example "☐ ▸ Groceries (5)".
  - The widget cannot change the state; tapping any row opens the note.
- Colours follow the app theme sent over the bridge. Until the app reports one, use the system day/night colours via `SetColorInt`.
- Text uses `CreateConfigurationContext(appLocale)`; launchers resolve `@string` in the system locale.

**States:** signed out (token missing or invalid → "Open app to sign in"), loading, empty, target deleted (→ reconfigure), normal.

**Clicks**
- The list template `PendingIntent` is `Mutable | UpdateCurrent` with an explicit component. Each row sets a fill-in intent with `noteId`.
- All other `PendingIntent`s are `Immutable`, with request codes unique per widget id.

**Configure activities**
- Native lists of groups or notes, read from the cache.
- They save the choice per widget id, render the first update themselves, and return `RESULT_OK` with the widget id.

**Lifecycle:** `OnUpdate` only renders from the cache and makes sure the job is scheduled; it never touches the network.

**Details settled in P11**
- The widgets show notes in the order of the data: the server's `GET /api/Widget` and the app's snapshot both list pinned notes first, then by key, and groups by their manual order. Neither the renderer nor the configure activities sort, so the group list of `GroupWidgetConfigureActivity` follows the manual order.
- The All widget leaves out the notes of groups with `hiddenFromHome`, like the home page. The Group widget and the Single widget (and its configure list) still show them.
- A pinned note's card has a pin icon (`ic_widget_pin`, tinted with the muted text colour through `setColorFilter`) at the end of its title row. The row (`card_header`) is shown when the note has a title or is pinned, so an untitled pinned note gets the icon alone. Its content description is `widget_pinned`.
- `WidgetNoteData.Pinned` and `WidgetGroupData.HiddenFromHome` aren't `required`: caches written before 1.1 still read, with both false.

**Details settled in P12** (formats, §3.11)
- `WidgetRenderer.AppendRuns` maps the runs to spans:
  - `StyleSpan` (bold, italic or both) and `UnderlineSpan`;
  - `ForegroundColorSpan` with the light or dark shade, by the widget's theme;
  - `RelativeSizeSpan` for sizes other than 1;
  - `SuperscriptSpan` or `SubscriptSpan`, each with `RelativeSizeSpan(0.75)`.
- The caps (15 lines or 600 characters a card, the characters of an entry) count shown characters, so a cut never splits a tag. White space at the end of the shown text is dropped.
- The Single widget parses the whole text before it cuts it into rows (`TextFormat.SplitLines`), so a format can run across rows.
- In a ticked entry, the box and the hidden-entry count get the muted colour. Coloured runs keep their colour at the muted colour's alpha, and the rest gets the muted colour, so no two colour spans overlap. The whole entry is struck through.
- `GetHeadline` strips the tags (`TextFormat.Strip`), so a title taken from the first line and the Single widget's configure list show plain text.

**Details settled in P13** (separators, §3.11)
- In a card's text (All and Group widgets) RemoteViews keep only the platform's parcelable spans, so `AppendSeparator` draws the line as three paragraphs that each hold a zero-width space: an 8 dp space, the 1 dp line, an 8 dp space. `LineHeightSpan.Standard` sets each paragraph's height, `LineBackgroundSpan.Standard` fills the middle one with the separator colour, and `RelativeSizeSpan(0.1)` keeps the font's own padding from making it taller at the start or end of the text. A paragraph background spans the text's whole width, so a nested separator entry ignores its indentation there. A separator entry has no box, strike-through or hidden-entry count. A "…" right after a separator goes on a line of its own.
- The Single widget gives a separator line or entry its own row, `widget_separator` (a 1 dp `FrameLayout` with 12 dp above and below, about as tall as a text row), so the collection has three view types. An entry with a separator among other lines stays one row and uses the spans.
- The separator colour is `Palette.Separator` (and `@color/widget_separator` for the layout's first frame): #61000000 light, #61FFFFFF dark. The spans take the app's theme, as coloured text does; the row's line follows the launcher's night mode until the app reports a theme.
- `GetHeadline` skips separator lines, and for checklists it starts at the first entry that isn't a separator.

**Details settled in P16** (code, §3.11)
- Code runs get `TypefaceSpan("monospace")` and `RelativeSizeSpan(0.875)`. The system's monospace font (DroidSansMono) has only a regular face, so bold or italic code shows regular in the widgets; the app shows it bold.
- The tint is `Palette.Code` (#0F000000 light, #0FFFFFFF dark, the SPA's 6%). Inline code gets a `BackgroundColorSpan`.
- A block in a card's text gets `LineBackgroundSpan.Standard`, a band across the text's whole width. In a checklist entry a block is tinted behind its characters instead, like inline code, because a band ignores the entry's indentation and would cover its box.
- The Single widget tints a text's block rows with the row's background (`setBackgroundColor`), so the block has no gaps between rows. `SplitLines` keeps an empty code run on an empty line inside a block, so that line is still known as code.
- The widgets have no Copy button.

### 4.5 Background refresh
**Cache:** `FilesDir/widget-cache.json` holds `{source: App|Server, pending, revision, data}`. Writes go to a temp file followed by `File.Move(overwrite: true)`, under a process-wide `SemaphoreSlim`.

**Job** (platform `JobScheduler`. WorkManager uses `JobScheduler` underneath on these API levels, so battery behaviour is the same, and it avoids the Kotlin and Room binding stack.)
- `[Service(Name = "link.pegoth.notes.work.WidgetRefreshJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)] sealed class WidgetRefreshJob : JobService`.
- `OnStartJob` starts the work on a background `Task` with a `CancellationTokenSource`, returns `true`, and calls `JobFinished(params, wantsReschedule)` when done. `wantsReschedule` is true only for network errors and 5xx.
- `OnStopJob` cancels the token and returns `true`.
- Logic:
  - No token → do nothing.
  - Otherwise `GET /api/Widget` with `Authorization: Device <token>` and `If-None-Match`:
    | Response | Action |
    |---|---|
    | 304 | Nothing |
    | 200 | Replace the cache and re-render, unless `source == App && pending` |
    | 401 | Mark the token invalid and render the signed-out state |

**Scheduling**
- `WidgetScheduler` builds job 1 as `JobInfo.Builder(1, component).SetPeriodic(interval, interval / 3).SetRequiredNetworkType(NetworkType.Any).SetPersisted(true)` and schedules it. Scheduling is skipped when an identical job is already pending, because re-scheduling resets the period.
- The interval comes from the setting: 15 min to 6 h, or off. The default is 30 min.
- The job is scheduled only while at least one widget exists, and cancelled when the last one is removed. Count widgets across all three providers.
- The header refresh button schedules one-shot job 2, with the network constraint and no periodic setting.

**In-app changes:** a `snapshot` from the SPA writes the cache (`source: App`) and immediately re-renders every widget.

### 4.6 Toolchain and debugging (P9)
**Install** through the Visual Studio Installer (Visual Studio Community 2026, Modify → ".NET Multi-platform App UI development"), not with `dotnet workload install` or `-t:InstallAndroidDependencies`:
| Component | Id | Brings |
|---|---|---|
| .NET MAUI for Android | `Microsoft.VisualStudio.ComponentGroup.Maui.Android` | ".NET SDK for Android" (`android`), the .NET Android workload 37.2.31 for SDK band 11.0.100; Visual Studio's Android SDK Manager, Device Manager and debugger |
| Android SDK setup | `Component.Android.SDK.MAUI` | platforms android-37.0 and android-36, build-tools 37.0.0, platform-tools 37.0.1 and cmdline-tools in `C:\Program Files (x86)\Android\android-sdk` |
| OpenJDK | `Component.OpenJDK` | Microsoft OpenJDK 21 in `C:\Program Files\Android\openjdk\jdk-21.0.13.1` |

**Setup notes**
- Visual Studio records both folders in `HKCU\Software\Xamarin\VisualStudio\18.0_<instance>\Android` (`AndroidSdkDirectory`, `JavaSdkDirectory`). Neither `ANDROID_HOME` nor `JAVA_HOME` is set, and `dotnet build` finds both by itself (verified in P9). The SDK's own `sdkmanager` and `avdmanager` do need `JAVA_HOME`, and `sdkmanager` needs an elevated shell, because the SDK is under Program Files (x86).
- `net11.0-android` targets API 37 with this workload.
- Keep only one adb on PATH, because two versions keep restarting each other's server. PATH has `C:\Program Files (x86)\Android\android-sdk\platform-tools` (adb 37.0.1, and `sqlite3` 3.50); the older `E:\Programs\platform-tools` (adb 36.0.0) is no longer on it.
- Use a physical phone with USB or Wi-Fi debugging, or an emulator added with Visual Studio's Android Device Manager (an API 35+ x86_64 image; needs the Windows Hypervisor Platform).

**Running and debugging**
- Dev loop: `adb reverse tcp:9853 tcp:9853` (and `tcp:9851` for the prod-like build), then `dotnet build Notes.Droid/Notes.Droid.csproj -t:Run -f net11.0-android`.
- In Debug the WebView loads the Vite dev server, so HMR works inside the app.
- VS Code tasks: `android: reverse`, `android: run` (reverse, then `-t:Run`) and `android: logcat`.
- WebView JavaScript: `chrome://inspect` (or `edge://inspect`). Debug builds expose the DevTools socket `webview_devtools_remote_<pid>`; `adb forward tcp:9229 localabstract:webview_devtools_remote_<pid>` makes it reachable over CDP (`http://localhost:9229/json`) for scripted checks.
- Native breakpoints work in VS Code with the .NET MAUI extension (verified in P9 with 11.0.179): the launch configuration "Android app" (`type: maui`, `project` set to `Notes.Droid.csproj`) runs the task `android: debug build` (`android: reverse`, then the extension's `maui: Build`), deploys and attaches the CoreCLR debugger. Pick the device first with ".NET MAUI: Select Android Device" or the `{ }` item next to "C#" in the status bar. Visual Studio and Rider also work.
- The extension warns that `platforms;android-37.0` is missing: the Visual Studio Installer put that platform in without its `package.xml`, so `sdkmanager --list_installed` doesn't list it. The build uses it anyway; ignore the warning.
- Logs: `adb logcat -s Notes:V WebConsole:V`.

**Emulator notes (P9)**
- The AVD `pixel_7_pro` (Pixel 7 Pro, `system-images;android-36.1;google_apis_playstore;x86_64`, Android 16, WebView 134) runs on emulator 35.5.10 from Visual Studio. Its default GPU mode failed with "Could not start emulator using HOST GPU Mode"; `emulator -avd pixel_7_pro -gpu swiftshader_indirect` works. Device Manager's Start worked on a later try.
- Airplane mode doesn't cut the app off from the PC: `adb reverse` runs over the adb connection. To make the server unreachable, remove the reverse (`adb reverse --remove tcp:9851`).
- `adb shell input` taps can be taken as stylus input, which opens Gboard's handwriting tutorial over the page. Use `input touchscreen tap`, and turn handwriting off with `adb shell settings put secure stylus_handwriting_enabled 0`.

**Details settled in P9** (§4.1–§4.3)
- **Look:** a status-bar strip (a `View` sized from the top inset) takes the app bar colour, `#1867C0` light and `#2196F3` dark, so the page doesn't sit under the status bar. The left, right and bottom insets (system bars, cutout, IME) pad the root. The page background is `#FFFFFF` or `#121212`, the navigation bar is transparent with dark icons on light pages. The launcher icon is an adaptive icon: the `favicon.svg` glyph in white on `#1867C0`, also used as the monochrome layer.
- **Theme and language:** the SPA sends `theme` and `locale` on start and on every change. The app stores them and applies them with `UiModeManager.SetApplicationNightMode` and `LocaleManager.ApplicationLocales`, so `SettingsActivity` and the error view follow the app rather than the system. Before the first `theme`, the system night mode applies.
- **Navigation:** `ShouldOverrideUrlLoading` keeps main-frame URLs of the loaded origin in the WebView and opens everything else with an `ActionView` intent. Switching servers clears the WebView history once the new page has loaded, so Back never returns to the old server.
- **Error view:** shown on a main-frame `OnReceivedError` or an HTTP status ≥ 500, and hidden by the next successful load. It is opaque (the theme background) and clickable, so the WebView's own error page stays hidden. Its texts are set when it is shown, so they follow the current language. Retry reloads the current URL of the loaded origin; Settings opens `SettingsActivity`. With the service worker installed, an unreachable server never shows it: the cached app loads.
- **`SettingsActivity`:** `AppSettings.NormalizeServerUrl` accepts http or https with a host, no user info, no path beyond `/`, no query or fragment, and keeps scheme, host and port. Plain http is allowed only for `localhost` and `127.0.0.1` (matching the network security config). Save checks `GET /api/Info` (10 s timeout): an answer with an error status or without a positive `protocolVersion` is "not a Notes server", a failed connection is "the server didn't answer: <reason>". Saving the default URL removes the stored value. `MainActivity.OnResume` reloads when the URL changed, else it sends `syncNow`.
- **Local network** (added after the first release): Android 17 blocks the local-network connections of apps targeting API 37 until the user grants the runtime permission `ACCESS_LOCAL_NETWORK`. A blocked TCP connection times out, so a server whose name resolves to a LAN address (`notes.pegoth.link` at home) showed the error view, and Settings reported `net_http_request_timedout`; the WebView inherits the app's permission state. `LocalNetwork.MustRequestAsync` resolves the server's host when the permission is missing (Android 17 and later only) and treats private IPv4, link-local, IPv6 site-local or unique local addresses and `.local` names as local. `MainActivity` then asks before it loads the page: granted loads it, denied shows the error view with the permission text, and Retry asks again. `SettingsActivity` asks before its `/api/Info` check and reports a refusal. The widget job doesn't ask; it works once the app has the permission.
- **Bridge:** messages from other frames are ignored. `setWidgetRefresh` accepts only `AppSettings.WidgetRefreshChoices` (0, 15, 30, 60, 120, 360). The bridge DTOs are in `Bridge/BridgeMessages.cs` with a source-generated `NotesJsonContext`.
- **SPA:** `main.ts` calls `startNative()` after mounting. The login page waits up to 1 s for the hello (`getNativeInfo()`), sends `kind: "App"` and its `deviceName`, and posts `loggedIn` after the session is stored. Logout posts `clearDeviceToken` after deleting the local data. Settings shows the "Android app" card (`SettingsAndroid.vue`, `#android`): the server, the app version and device name, the widget refresh choice (it takes effect with P10's job) and "Change server".
- **Cookies on one host:** cookies don't depend on the port, so a session cookie from :9853 also works on :9851. A server switch between two local ports still shows the login page, because each origin has its own cached session (`stores/session.ts`).

**Details settled in P10** (§4.3–§4.5, §5)
- **Manifest:** `RECEIVE_BOOT_COMPLETED` for the persisted job, and `ACCESS_NETWORK_STATE`, without which API 34+ refuses a job with a network constraint. The three providers, the job and `PackageReplacedReceiver` (`MY_PACKAGE_REPLACED`) have fixed names under `link.pegoth.notes.widget.*` and `link.pegoth.notes.work.*`.
- **Jobs and updates:** installing an update stops the app, which cancels its jobs and leaves the launcher with views built from the old resources. `PackageReplacedReceiver` reschedules and redraws; a force-stop is covered by the `APPWIDGET_UPDATE` the system sends afterwards. Receivers do their work with `GoAsync` on a background task, because the cache can be large.
- **Bridge:** incoming messages are handled one at a time, in order, off the UI thread (`snapshot` writes a file). A 401 forgets the token only when it is still the stored one, so a token the SPA has just replaced survives a late job.
- **Device token:** the SPA mints it after the hello, after every login (the stored token may belong to an earlier session), on `syncNow` and on `deviceTokenInvalid`, only while online and signed in. The request is a background one, so a network error raises no alert; a 403 (a web session inside the app) stops further tries until the page reloads. Logout and a server change forget the token and clear the cache, so every widget shows the signed-out state.
- **Snapshot:** sent 1 s after the last change and only when it differs from the previous one. `pending` stays true while anything is unsynced, and a server refresh doesn't overwrite an App snapshot that is still pending.
- **Rendering:** the caps of §4.4, plus at most 100,000 characters per update, to stay well below the binder transaction limit. Long notes end with a "More in the app…" row. Dividers are empty `FrameLayout`s, because `RemoteViews` refuse a plain `View`. The All widget's title is the app name in the app's language ("Notes" / "Jegyzetek").
- **States and taps:** the signed-out state opens the app; a deleted target ("This note was deleted. Tap to choose another one.") opens the configure activity; rows open their note, and the header opens the list, group or note.
- **Opening from a widget:** on a cold start the WebView loads the note's or group's address; once the bridge is connected, `openNote`/`openGroup` go over it. A note opens over the notes page that is open (or over all notes), and when a dialog is already open it shows the new note in it (`openNoteDialog`), so one Back still closes it. The editor syncs once before saying a note doesn't exist, because a widget can name a note this device hasn't pulled yet.
- **Back over a widget-opened note:** Chromium skips history entries a script pushed without a user gesture, so `CanGoBack()` stays false and Back would leave the app with the dialog open. The SPA reports `noteDialog {open}` whenever the `note` query appears or goes away; while it is open (and the bridge is connected) `MainActivity` keeps its Back callback registered and sends `back`, and the SPA closes the dialog through `closeNoteDialog`. A page load resets the flag.
- **Configure activities:** a plain list with the current choice highlighted by a light tint of the app colour (`configure_choice`), one line per group or note, and a second line with the note's group. Backing out without a choice leaves the widget as it was (or removes a new one).
- **CI (`android.yml`):** `-t:InstallAndroidDependencies` installs the SDK packages on the runner; the version code is the run number and, on a tag, the display version comes from the tag. The APK is a workflow artifact, and also a Release asset on tags. Checked locally: a Release `dotnet publish` with a throwaway keystore and the same signing properties produces `link.pegoth.notes-Signed.apk`.

---

### 4.7 Self-update (P14, added after 1.3.0)
The app is sideloaded from the GitHub Releases of `android.yml`, so it updates itself from them, like other apps outside the Play Store. Only the app changes: the server, the SPA and the sync protocol know nothing about it.

**Releases**
- The repo is private, so the app reads its releases through the GitHub API with a fine-grained token (Contents: Read-only, only `Pegoth/Notes`), built into the APK from the `UPDATER_TOKEN` secret (§5). Anyone holding the APK can extract the token; the user accepted that, being effectively its only user.
- csproj properties, written into the assembly as `AssemblyMetadata` like `NotesServerUrl` and read by `AppSettings`:
  - `UpdaterToken`: empty by default, which turns the updater off (local and Debug builds; Settings then hides its section);
  - `UpdateRepository`: `Pegoth/Notes`;
  - `UpdateApiUrl`: `https://api.github.com`; tests point it at a fake server.
- `UpdateChecker` calls `GET {UpdateApiUrl}/repos/{UpdateRepository}/releases?per_page=30` with `Authorization: Bearer <token>`, `Accept: application/vnd.github+json`, `X-GitHub-Api-Version: 2022-11-28` and `User-Agent: Notes-Android/1`. A 401, 403 or 404 means the token was refused (expired, revoked or without access).
- `UpdateSelection.Pick` (pure, linked into `Notes.API.Tests` and tested there) picks the highest `android-v` release whose version is 2–4 numbers, that is neither a draft nor a prerelease, and that has its `notes-<version>.apk` asset. It is offered when it is higher than the installed `VersionName`, compared as numbers with missing parts as 0 (1.10.0 > 1.9.0, 1.4 = 1.4.0). A manual-run build of the same version counts as equal. An installed version that isn't 2–4 numbers is never updated.

**When it checks**
- `MainActivity.OnResume` (a cold start included) calls `UpdateFlow.Resume`. The check runs when "Check for updates when the app opens" is on (the default) and the last answered check is at least 6 hours old. It is native, so it also works while the error view shows.
- A failed check (offline, a 5xx) isn't recorded, so the next resume tries again. Its errors are only logged: a check the user didn't ask for shows none.
- Native Settings has an "Updates" section: the installed version, the switch, and "Check now", which shows "Checking…", up to date, the refused token, or the error. When it finds an update, Settings closes and `MainActivity` offers it (`UpdateChecker.Offer` and `TakeOffered`), so one place owns the install.

**Prompt and install**
- The prompt is an `AlertDialog`: "Notes 1.4.0 is available (19 MB). You have 1.3.0.", with Update and Later. Later only dismisses it, so the next check offers it again. There is no "skip this version" and no release notes (the generated notes of a private repo are only a changelog link).
- Update first checks `CanRequestPackageInstalls()`. If Notes may not install apps, a dialog explains it and opens `ACTION_MANAGE_UNKNOWN_APP_SOURCES` for the package; back in the app, the update continues, or a toast says it wasn't installed. This comes before the download, so 19 MB isn't fetched for nothing.
- The download is `GET …/releases/assets/{id}` with `Accept: application/octet-stream`. Redirects are followed by hand, without the token, because GitHub's storage host refuses a request that carries a second credential. A read that stalls for 60 s fails it.
- The APK is streamed straight into a `PackageInstaller` session (`FullInstall`, `SetAppPackageName`, the size, `SetRequireUserAction(NotRequired)`), behind a progress dialog with Cancel. A failure or Cancel abandons the session; there is no temporary file.
- `Commit` sends the result to `InstallResultReceiver` (`link.pegoth.notes.update.InstallResultReceiver`, not exported) through a mutable broadcast `PendingIntent`:
  - `STATUS_PENDING_USER_ACTION`: it starts the system's confirmation (`EXTRA_INTENT`, with `NEW_TASK`);
  - `STATUS_SUCCESS`: the system has stopped the app, `PackageReplacedReceiver` restores the widgets, and the app isn't restarted;
  - `STATUS_FAILURE_ABORTED` (the confirmation was declined): a "cancelled" toast; any other failure: a toast with the system's message.
- Android itself only installs an APK signed with the same key and with a version code that isn't lower, so a wrong or tampered file can't replace the app.

**Details settled in P14** (checked on the emulator, Android 16, against a fake releases server)
- **The system confirmation:** it is skipped only when the app is the installer of record *and* holds `UPDATE_PACKAGES_WITHOUT_USER_ACTION`. An app installed by `adb`, a browser or a file manager has no installer of record, so its first self-update asks ("Do you want to update this app?"); after that it is its own installer, and the next updates skip the question. Without the permission the question came every time.
- **Play Protect:** an APK Google hasn't seen gets "App scan recommended" (Scan app, Don't install app, and under More details "Install without scanning") before it installs, even when the system confirmation is skipped. It comes from the system's verifier, not from the app, so the app can't avoid it. It was seen with local, debug-signed test builds; what the CI-signed release APKs get on the phone is still to be seen.
- Starting the confirmation from `InstallResultReceiver` is allowed while the app is on screen (logcat: `BAL_ALLOW_VISIBLE_WINDOW`). Whether it still starts after the user left the app during the download wasn't checked.
- A declined confirmation reports `STATUS_FAILURE_ABORTED`, a wrong key `INSTALL_FAILED_UPDATE_INCOMPATIBLE` (in the toast, cut to two lines). A cancelled download abandons the session, and none is left behind.
- The trimmed Release build shows .NET's exception messages as resource keys (`net_http_message_not_success_statuscode_reason`), so the checker reports a failed status as `HTTP <code>`, and timeouts as `timeout`.
- The download follows GitHub's redirect without the token; the fake storage host refused any request that carried one, and it got none.
- The real token works: a manual `android.yml` run built the APK without the missing-secret warning, and on the user's phone its "Check now" against the GitHub API said up to date (against `android-v1.3.0`).

## 5. Docker, CI/CD, VS Code

**Dockerfile** (multi-stage)
- **base:** `mcr.microsoft.com/dotnet/aspnet:11.0`, `USER $APP_UID`, `EXPOSE 8080 8081`.
- **build:** `sdk:11.0` with `ARG NUGET_USER` and `ARG NUGET_PASS`.
  - Copy the API and Persistence csproj files.
  - `dotnet nuget add source -u $NUGET_USER -p $NUGET_PASS --store-password-in-clear-text https://nuget.pkg.github.com/Pegoth/index.json`.
  - Restore, copy everything, then build `Notes.API`.
- **client-build:** `oven/bun:1`. Copy `package.json` and `bun.lock`, run `bun install --frozen-lockfile`, copy the client, then `bun build-only`.
- **publish:** `dotnet publish /p:UseAppHost=false`.
- **final:** copy the publish output, copy the client `dist` into `./wwwroot`, and `ENTRYPOINT ["dotnet", "Notes.API.dll"]`.
- **At runtime:** `Database=/data/notes.db`, a volume at `/data`, `DEFAULT_USER`/`DEFAULT_PASS`, `DATABASE_KEY` (optional, §2.3), and `ForwardedHeaders__*` when running behind a proxy. The Dockerfile sets only `Database`; `DATABASE_KEY` never goes in it.

**Deployment: Unraid + SWAG at `https://notes.pegoth.link`**
- **Container on Unraid:**
  - Image `ghcr.io/pegoth/notes:latest` (or a version such as `:1.2.0` to pin one), container name `notes`.
  - Attach it to the same user-defined Docker network as SWAG (the SWAG convention, e.g. `proxynet`). It doesn't need a published host port.
  - Volume `/mnt/user/appdata/notes` → `/data`.
  - Environment:
    - `Database=/data/notes.db`;
    - `DEFAULT_USER` / `DEFAULT_PASS`, for the first start only;
    - `DATABASE_KEY=<a long random passphrase>`, as a masked variable of the container template (P7.2). On the first start with it, an existing plain `notes.db` is encrypted in place (the log says so); keep the key in a password manager, apart from the appdata backups, because the database can't be opened without it;
    - `ForwardedHeaders__KnownIPNetworks__0=<that network's subnet>`, found with `docker network inspect proxynet`.
  - The app listens on plain http 8080 inside the network; TLS ends at SWAG.
- **SWAG** is configured manually on the server by the user; the repo contains no proxy config. What the app expects from it:
  - It proxies `notes.*` to `http://notes:8080`.
  - SWAG's standard `proxy.conf` already sends `X-Forwarded-For`, `X-Forwarded-Proto` and `Host`. That is why `UseForwardedHeaders` with `KnownIPNetworks` is needed: without it, the per-IP limits and the session IPs would all see SWAG's address.
  - Do **not** enable SWAG's Authelia or Authentik includes on this site. The app has its own auth, and an SSO redirect would break the API, the PWA and the widget.
  - `notes` must be covered by SWAG's certificate (`SUBDOMAINS` or a wildcard), and DNS for `notes.pegoth.link` must point at SWAG.
  - Check with `curl -I https://notes.pegoth.link/` that no security header is sent twice (SWAG's `ssl.conf` can add some of its own).
- **Updates:** push a tag such as `v1.2.0`, wait for the workflow, then pull the new image and recreate the container, for example from the Unraid Docker tab. The SQLite file in `/data` survives; migrations run at startup.

**`.github/workflows/build_deploy.yml`** (tags like `v1.2.0`, or a manual run)
- The trigger is the tag filter `v[0-9]+.[0-9]+.[0-9]+`, the same scheme as the app's `android-v*` tags without the prefix; other tags don't start it.
- Image tags (`docker/metadata-action`): a version tag gives `1.2.0` and `latest`; a manual run gives the branch name (e.g. `dev`) and never `latest`.
1. **`test` job:**
   - `actions/setup-dotnet` (`dotnet-version: 11`, private-feed `source-url`, `NUGET_AUTH_TOKEN: ${{ secrets.GITHUB_TOKEN }}`), then `dotnet test Notes.API.Tests/Notes.API.Tests.csproj` (not the solution, which holds the Android app since P9).
   - `oven-sh/setup-bun`, then `bun install --frozen-lockfile`, `bun run lint`, `bun run type-check` and `bun run test`.
2. **`build-and-push-image` job**, after `test`:
   - `actions/checkout@v7`, `docker/login-action@v4` (ghcr.io), `docker/metadata-action@v6`, `docker/build-push-action@v7`.
   - Build args `NUGET_USER=${{ github.actor }}` and `NUGET_PASS=${{ secrets.GITHUB_TOKEN }}`.
   - Permissions: contents read, packages write.

The new repo must be granted access to the private `LogWrapper` package ("Manage Actions access").

**`.github/workflows/android.yml`** (`android-v*` tags or manual dispatch)
- Runs on `ubuntu-latest`: setup-dotnet 11, setup-java (Microsoft 21), `dotnet workload install android`, then `-t:InstallAndroidDependencies` (with `AcceptAndroidSDKLicenses=True`) for the SDK platform the workload needs.
- Decode the keystore from the secret `ANDROID_KEYSTORE_BASE64` into `$RUNNER_TEMP`; the job fails with a pointer to this section when the secret is missing, and removes the file at the end even on failure.
- `dotnet publish Notes.Droid/Notes.Droid.csproj -c Release -f net11.0-android` with:
  - `-p:AndroidKeyStore=true`, alias `notes`, and the `env:` passwords from `ANDROID_STORE_PASS` and `ANDROID_KEY_PASS`, so they never appear on a command line;
  - `-p:ApplicationVersion=${{ github.run_number }}` (the version code; it only grows) and `-p:ApplicationDisplayVersion` (the version name): on a tag it comes from the tag (`android-v1.2.0` → `1.2.0`), otherwise from `ApplicationDisplayVersion` in `Notes.Droid.csproj`. The first step checks that it looks like `1.2.0` (2–4 numbers) and stops the run otherwise;
  - the server URL comes from the csproj default (`https://notes.pegoth.link`); an optional `NOTES_SERVER_URL` repo variable overrides it with `-p:NotesServerUrl=…`;
  - the self-update's token from the `UPDATER_TOKEN` secret, as the environment variable `UpdaterToken` (P14, §4.7).
- The signed APK is named by its version: `notes-1.2.0.apk` on a tag, `notes-1.2.0-<run>.apk` on a manual run (the run number keeps manual builds of one version apart). It is uploaded as a workflow artifact of the same name; on a tag it is also attached to a GitHub Release with generated notes.

**Release keystore (the user's, once)**
1. Create it with the JDK from §4.6, outside the repo (`*.keystore` and `*.jks` are git-ignored anyway):
   ```powershell
   & "C:\Program Files\Android\openjdk\jdk-21.0.13.1\bin\keytool.exe" -genkeypair -v -keystore notes.keystore -alias notes -keyalg RSA -keysize 4096 -validity 36500 -storetype PKCS12
   ```
   keytool asks for the password and the certificate names. A PKCS12 store has one password, which is also the key's.
2. Keep `notes.keystore` and its password in the password manager, with a backup elsewhere. Losing either means a new signing key: every phone must uninstall the app, which removes its placed widgets.
3. Copy the keystore as base64:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("notes.keystore")) | Set-Clipboard
   ```
4. In the GitHub repo (Settings → Secrets and variables → Actions), add the secrets `ANDROID_KEYSTORE_BASE64` (the clipboard), `ANDROID_STORE_PASS` and `ANDROID_KEY_PASS` (both the keystore password). Optionally add the variable `NOTES_SERVER_URL`.
   - Since P14 also add `UPDATER_TOKEN`, the self-update's token (§4.7): a fine-grained personal access token whose repository access is only `Pegoth/Notes`, with the single permission **Contents: Read-only**. The publish step passes it to MSBuild as the environment variable `UpdaterToken` (MSBuild reads environment variables as properties), so it never appears on a command line. Without it the step writes a warning, and the APK has no updater.
   - The token ends up in the APK, where anyone holding the file can read it; that was accepted (§4.7). When it expires or is revoked, the app can't update itself: create a new token, replace the secret, and install the next APK by hand once.
5. Run the workflow from the Actions tab, or push a tag such as `android-v1.0.0`.

Debug builds are signed with the machine's own debug keystore. An APK signed with another key can't update an installed one: switching between a CI build and a local Debug build needs an uninstall first.

**Root `.vscode/`**
- `launch.json`:
  - "Aspire AppHost": `type: aspire`, `preLaunchTask: build`, program `Notes.Aspire/Notes.Aspire.csproj`, `launchProfile: https`, `dashboardBrowser: debugFirefox`.
  - "Client (Firefox)": url `http://localhost:9853`, `webRoot` = `Notes.Client`, `port: 6001`, `preLaunchTask: wait-for-client`.
  - A compound "Aspire + Firefox" with `stopAll`.
- `tasks.json`:
  - `build`: `dotnet build Notes.Aspire/Notes.Aspire.csproj` with `$msCompile` (since P9; the solution would also build the Android app).
  - `wait-for-client`: PowerShell polls `http://localhost:9853` for up to 3 minutes.
  - `android: reverse`, `android: run` and `android: logcat`.
- `extensions.json`: `microsoft-aspire.aspire-vscode`, `ms-dotnettools.csharp`, `firefox-devtools.vscode-firefox-debug`.

---

## 6. Phases
**Git workflow during the plan**
- P1 runs `git init` on `master` and then creates the `dev` branch. All plan work is committed to `dev`.
- P1 deletes `pre-plan.md` before its commit. `docs/plan.md` replaces it, so `pre-plan.md` never enters the repo.
- Pushing to `dev` doesn't trigger the deploy workflow, which runs only on `v*` version tags or by hand (originally on pushes to `master`; changed before the first deployment). Merging to `master` and pushing release tags are up to the user.
- P1 also needs the GitHub remote. If the repo doesn't exist yet, ask the user to create it (or for permission to create it with `gh`) before the first push.

**Every phase ends with, in this order:**
1. The formatting pass (§1.4). This is the only one in the phase.
2. All builds, lint, type-check and tests passing.
3. An update to CLAUDE.md's **Implementation status**.
4. An **automatic commit** on `dev`, using the user's git-commit format (the `git-commit` skill), followed by `git push origin dev`. No confirmation is needed for this commit and push.
5. Ask the user whether to continue with the next phase. Don't start it without a yes.

| # | Phase | Key deliverables | Verify / done |
|---|---|---|---|
| P1 | Foundation | `git init` (branch `master`, then `dev`); delete `pre-plan.md`; repo files from §1.1; `docs/plan.md`; CLAUDE.md skeleton; Persistence (all tables from §2.4, converters, design-time factory, `Initial` migration); API `Program.cs` (§2.2, auth still stubbed); `InfoController`; Aspire AppHost; client scaffold with shell (App, Menu, drawer, DarkModeToggle, language select, AlertHolder, PageTitle, Tooltip, ConfirmDialog, i18n en/hu); Dockerfile; workflows; `.vscode` | `dotnet build Notes.slnx`; `aspire run` (or F5); `curl -k https://localhost:9852/api/Info`; `bun run lint`, `bun run build`; Playwright snapshots at 1280 and 390 px in both themes and languages; `dev.db` migrated |
| P2 | Server auth | `Authentication/` (handler, policies, result handler, `FreshSessionRequirement`), `SessionService`, `LoginThrottleService`, `ClientHeaderMiddleware`, rate limiter, Auth, Account and Admin controllers, seeding, expired-session purge, `Notes.API.Tests` | `dotnet test`: cookie flags, missing header → 400, 6th bad login → 429, immediate revoke, 403 reauth code, device-session cascade, last-admin guard |
| P3 | Client auth UI | `api.ts` (header, error codes, 401/403/426 rules), NSwag generation, `sessionStore`, login page, UserMenu, ReauthDialog, Settings (Account, Sessions, About), admin page | lint, type-check, build; Playwright: login, wrong password, password change revokes others, session revoke, admin flows with the re-prompt (`ReauthenticationMinutes=1`) |
| P4 | Server sync | `SyncService`/`SyncController` (§2.7), Items converter, `WidgetController`, tombstone purge, tests | `dotnet test`: create/update, stale push → Conflict, another user's id → Rejected, group cascade, purge → full, `since > SyncRevision` → full, 20 parallel pushes → distinct increasing revisions, widget 200/304/200, cookie session refused on `/api/Widget`; regenerate `api.ts` |
| P5 | Client data layer | `db/`, `sync/` (engine, merge, textMerge, checklistMerge, keys), `stores/notes`, `stores/sync`, `SyncStatus` | `bun run test`: merge truth tables, tie-repair convergence, lost-response echo, edit during an in-flight push, full resync keeps dirty rows, Rejected not retried; two browser profiles sync through the real API |
| P6 | Notes UI | `index.vue`, `groups/[id].vue`, `NotesGrid`, `NoteCard`, `NoteEditorDialog` (text notes, autosave, group select, delete, type conversion), groups drawer and Settings groups section | Playwright at desktop and 390×844: new note at the top, drag reorder persists after reload and in a second profile, group filter, deleting a group keeps its notes, Back closes the dialog, empty new note discarded, conflicting edit from a PowerShell session → merge or conflict copy |
| P7 | Checklist editor | `checklistTree.ts`, `ChecklistEditor`, `ChecklistRow`, `useTreeDrag`, keyboard rules, synced `collapsed` flag, interactive `ChecklistPreview` on cards (tick and collapse) | vitest for tree operations and `collapsed` merging; Playwright key flows (Enter splitting an entry, Shift/Ctrl/Alt+Enter, Backspace merging entries), the remove button with its confirmation, drag to a child and to the root, cascade check in the editor **and on a card** (without opening the dialog), collapse on a card shows up in a second profile, touch emulation |
| P7.1 | Notes UI changes (added after P7) | Multi-line entries in the checklist ↔ text conversion (§3.5), editor toolbar order, Settings order, top-right notes toolbar with the Card/Continuous view select, scrolling cards without "+N more", the Edit button, ticking by the entry text, Esc cancelling a note drag, batched preview rendering (§3.3–§3.5) | vitest for the conversion; Playwright at 1280 and 390×844: toolbar, both view modes (kept after reload), scrolling cards, Edit button, text ticking (not while selecting), editor toolbar, Settings order, reorder saves, a CDP `dragCancel` puts the note back, the conversion round trip in the editor; preview render time with a 2000-entry card on `publish:local` |
| P7.2 | Checklist entries table and encryption at rest (added after P7) | `NoteEntries` table and its migration from the JSON column (§2.4), `SyncService`/`WidgetController` on rows; SQLite3MC, `DATABASE_KEY` and the startup conversion (§2.3) | `dotnet test`: reshaped trees round-trip, unchanged checklists keep their revision, shared entry ids in a conflict copy, delete/purge/user deletion leave no rows, the migration from JSON, `EncryptionTests`; `dev.db` migrates with identical pulled trees; `generate:api` unchanged; a keyed run on a copy of `dev.db` converts it, serves the same trees and never logs the key |
| P8 | PWA and offline | VitePWA config, manifest and icons, `ReloadPrompt`, `storage.persist`, 426 handling, `publish:local` | Serve from :9851, go offline in Playwright (`setOffline`) and reload: the shell and data render and edits work; back online they push; a new build shows the reload prompt; Cache Storage holds no `/api` responses |
| P9 | Android shell | Toolchain (§4.6, confirm first); `Notes.Droid` project, `MainActivity`, `SettingsActivity`, `AppSettings`, bridge, insets, back handling, error view, icons; SPA `native.ts` and the Settings "Android app" section | `-t:Run` on a device or emulator; login survives `adb shell am force-stop`; with the URL on :9851, an airplane-mode cold start works offline and syncs on reconnect; the keyboard doesn't cover the editor; Back closes the dialog and then exits; `chrome://inspect` works |
| P10 | Widgets and Android CI | Providers, renderer (including collapse markers), configure activities, cache, refresh job and scheduler, device-token flow, snapshot publisher, `android.yml` | §8 Android checklist; CI produces a signed APK |
| P11 | Pins, group order and hidden groups, editing and input (added after 1.0.1) | `Pinned`, group `SortKey` and `HiddenFromHome` with the `GroupOrderAndPins` migration and `GroupKeyBackfill` (§2.4), protocol 2 (§2.7); Dexie v2 (§3.7); pinned and normal sections, the pin button, a card click opening the editor from 600 px, ticking only by the entry text or box, the coarse-pointer card scrollbar, pull to sync (§3.4, §3.5); the editor's Tab and Shift+Tab focus rules, the title focused for new notes, checklist indent and unindent (§3.5, §3.6); group order and hiding in Settings (§3.3); the widget pin icon and the All widget leaving out hidden groups (§4.4); version 1.1.0 | `dotnet test`: the new fields round-trip and count as changes, the backfill is alphabetical per user, protocol 1 → 426; vitest: merge tables, the Dexie upgrade, per-section tie repair, `indentItem`/`outdentItem`; Playwright at 1280 and 390×844: pinning, drags staying in their section, card clicks, the focus table, indent and unindent, hidden and reordered groups in a second profile; emulator: the card scrollbar, pull to sync in the app, the widgets |
| P12 | Text formatting (added after 1.1.1) | The tag syntax and the TypeScript parser with shared cases (§3.11); formatted cards, the editor's format bar, preview and help (§3.4, §3.5, §3.11); formats balanced in text → checklist (§3.5, §3.11); the C# parser and formatted widgets (§4.4); version 1.2.0 | vitest: the shared cases, `toggleFormat`, the conversion; `dotnet test`: the shared cases in C#; Playwright at 1280 and 390×844 in both themes and languages: wrapping and unwrapping in a text note and an entry, Ctrl+Z, the menus, the preview with ticking, help, cards, the conversion; a formatted 2000-entry card on `publish:local`; emulator: the format bar with the keyboard open, the widgets |
| P13 | Separators (added after 1.2.0) | Separator lines and entries in both parsers with shared cases (§3.11); drawn on cards, in the editor's preview and help (§3.4, §3.11); separator entries left alone in text → checklist (§3.5, §3.11); separators in the widgets (§4.4); version 1.3.0 | vitest: the shared cases, `isSeparatorLine`, the conversion; `dotnet test`: the shared cases and `IsSeparator` in C#; Playwright: cards of a text note and a checklist with separators (nested, with children, ticked, inside a format, inside a multi-line entry) at 1280 in both themes, the editor in edit mode and preview and help at 390×844, help in both languages; emulator: the app, the All widget's cards, the Single widget's rows for a text note and a checklist, both themes |
| P14 | App self-update (added after 1.3.0) | `UpdateSelection`, `UpdateChecker`, `UpdateInstaller`, `InstallResultReceiver` and `UpdateFlow` (§4.7); the Settings "Updates" section; `REQUEST_INSTALL_PACKAGES` (§4.1); the `UPDATER_TOKEN` secret in `android.yml` (§5); app version 1.4.0 (the server and the SPA stay at 1.3.0) | `dotnet test`: the `UpdateSelection` cases; emulator, against a fake releases server whose storage URL refuses a second credential: the prompt, the "Install unknown apps" round trip, the download and the confirmation, an update with the widgets kept, a second update, Later, the switch, Check now, a declined confirmation, an APK signed with another key, a refused token, offline, Cancel during the download, both languages; a manual `android.yml` run with the real token reports "up to date" |
| P15 | Device settings and widget wrapping (added after 1.4.0) | The Settings "This device" card with "Open notes only with the Edit button" in place of the 600 px rule (§3.3, §3.4); "Space used on this device" and clearer storage texts in the Sync card (§3.10); wrapped checklist lines under the entry's text in the widgets (§4.4); SPA and server 1.4.0, app 1.4.1 | vitest; Playwright at 1280 and 400 px: card clicks with the setting off and on (text, an entry's text, its box, the space beside it, the title), the default by width while the setting isn't saved, the cards in both languages; emulator: the All widget's cards with long, nested, collapsed, multi-line and ticked entries |
| P16 | Code (added after P15, in the same release) | Inline code and code blocks in both parsers with shared cases (§3.11); `CodeBlock` with Copy, the Code button, help, and code kept in one entry in text ↔ checklist (§3.4, §3.5, §3.11); code in the widgets (§4.4); no version change (SPA and server 1.4.0, app 1.4.1) | vitest: the shared cases, `toggleFormat` with code, the conversion; `dotnet test`: the shared cases, `SplitLines` and `Strip` with code; Playwright at 1200: cards with inline code and blocks (in a text note, an entry, a nested ticked entry), Copy (the clipboard, the tick, nothing opened or ticked), the Code button (a block, inline code, taking it away, Bold inside code, Ctrl+Z), the preview's sideways scroll, help, text → checklist → text; emulator: the All widget's cards, the Single widget's rows for a text note, Copy in the app pasted back from the Android clipboard |
| P17 | Filter and device view (added after 1.4.1) | The notes toolbar's Filter field with folded, typo-tolerant matching of whole notes, and its matches highlighted on the cards (§3.3, §3.4); the Notes view select moved to Settings → This device (§3.3); the Edit button only while "Open notes only with Editor button" is on, and the renamed setting (§3.3, §3.4); SPA and server 1.5.0 | vitest: folding, the query, `containsTerm` with each kind of error and the limits, the searchable text of both note types, `findMatches` over accents, typos and overlaps, `splitByRanges`, `rangesWithin`; the built-in browser at 800 px and 375×812: a typo, a body match, upper case, several words, no match, Clear, the filter emptied by a group change, the Notes view select and the switch in Settings, Continuous and Edit with the switch on, an untitled card without its header row, a card click opening the editor, both languages; the highlights in a title, bold and coloured text, inline code, a code block, plain and formatted entries, both themes, none in the editor's preview; the timing on a 100 000-character text |

## 7. Progress tracking (required by the pre-plan)
**CLAUDE.md** sections:
- **Commands**, **Configuration** and **Architecture**, grown each phase.
- **Reference project:**
  - `e:\Sources\VS\CS\Watched\` is the project the conventions come from. Use it for guidance when a detail isn't settled: config file shapes, component markup, workflow steps, debug setup.
  - `docs/plan.md` and this file take precedence where they differ.
  - It is read-only.
- **Implementation status:**
  - the phase checklist with completion dates;
  - "Next step" (the exact next action);
  - "Decisions and gotchas" (anything learned that the plan didn't say);
  - "Workflow while implementing the plan":
    - format only at the end of a phase;
    - commit and push to `dev` automatically at the end of a phase;
    - ask before starting the next phase;
    - once P10 is done, switch to formatting after every task (§1.4);
  - a pointer to `docs/plan.md`.

**`docs/plan.md`** is updated whenever a decision changes.

**One project memory** (`notes-progress`) points to these two files and to the reference project. Repo facts are not duplicated into memory.

## 8. Verification
**Automated**
- `dotnet test`: auth, sync and widget scenarios from P2/P4.
- `bun run test`: merge, keys, tree and engine, with fake-indexeddb and a fake API.
- `bun run lint` and `bun run type-check`.
- CI runs all of the above.

**Web (Playwright MCP)** against `http://localhost:9853` (dev) or `:9851` (prod-like):
- `browser_snapshot` for structure; `browser_resize` 390×844 for mobile.
- `browser_drag` for reordering; `browser_press_key` for Enter and its modifiers and Backspace.
- `browser_evaluate` to inspect Dexie record counts and the cursor.
- `browser_network_requests` to check the `X-Notes-Client` header and that `/api` responses aren't cached.
- `browser_console_messages` must show zero errors.
- `browser_run_code_unsafe` for `context.setOffline(true/false)`.
- A second "device" is a PowerShell `Invoke-RestMethod` session with its own cookie, pushing conflicting edits.

**Android (manual + adb)**
- Login persists after a force-stop.
- An offline cold start allows editing, and the edits sync on reconnect.
- Add all three widgets; resize and scroll them. Tapping opens the right note. Group and Single can be reconfigured.
- An edit in the app updates the widgets immediately.
- An edit on the web appears after the refresh button, or after forcing the job with `adb shell cmd jobscheduler run -f link.pegoth.notes 1`.
- Entries collapsed on the web are shown collapsed, with the "▸ (N)" marker, on the widget.
- Revoking the device session in Settings shows the widget sign-in state; reopening the app mints a new token.
- Logout clears the widgets.
- Theme and locale changes re-render the widgets.
- Widgets survive a reboot.
- `adb shell dumpsys jobscheduler` shows the periodic job only while widgets exist.

**Deployment**
- Locally: `docker build` with the NuGet build args, then run with a `/data` volume.
- With `DATABASE_KEY` and a copy of a plain database in the volume: the log reports the conversion, the app works, `notes.db` no longer starts with `SQLite format 3`, and DB Browser for SQLite (SQLCipher 4 settings) opens a copy with the key.
- Then on Unraid behind SWAG, at `https://notes.pegoth.link`, check that:
  - the SPA, `sw.js` (no-cache) and `/api/Info` are served;
  - the cookie is `__Host-notes_session` with `Secure`;
  - the Sessions list in Settings shows the real client IP, not SWAG's;
  - no header is duplicated;
  - a login survives a container restart.

## 9. Risks to verify early / open items
**Risks** (verify each at the start of its phase; record the outcome in CLAUDE.md)
- Aspire 17 `AddDotnetProject` with both an http and an https endpoint (P1).
- `vite-plugin-pwa` 2 with Vite 8's Rolldown build (P8). Verified in P8: 2.0.0 builds and precaches correctly.
- `vue-draggable-plus` inside a CSS grid with touch (P6).
- `Xamarin.AndroidX.WebKit` 1.18 `AddWebMessageListener`, and `RemoteCollectionItems` from C# (P9/P10). Verified in P9: `AddWebMessageListener` works (`window.NotesNative` is injected and the hello round trip works). `RemoteCollectionItems` is still to check in P10.
- `DoUpdateVisitedHistory` firing for `pushState` and `replaceState`, which drives the back callback registration (P9). Verified in P9: it fires for both. Chromium only counts a history entry for Back when a user gesture created it, so `CanGoBack()` stays false after a scripted `pushState` (for example one sent over CDP); test Back with real taps.
- Periodic job frequency when the app is in a rarely-used standby bucket (P10). Measure it with `dumpsys jobscheduler`; the in-app snapshot still updates the widgets immediately.
- VS Code debugging of non-MAUI Android projects (P9). Verified in P9: the .NET MAUI extension debugs `Notes.Droid` (§4.6).
- SQLite3MC's linux-x64 library (`libsqlite3mc.so`) on the `aspnet` image (P7.2). The publish output contains it. Verified 2026-12-11: the Unraid container runs with `DATABASE_KEY`, and the downloaded `notes.db` doesn't open without the key.

**Open items for the user**
- Choosing `DATABASE_KEY` for the Unraid template and backing it up apart from the data (P7.2). Done 2026-12-11: the key is set in the Unraid template, and DB Browser for SQLCipher opens a downloaded copy with it.
- Creating and backing up the release keystore (P10). Done 2026-12-11: the user created it and added the CI secrets, and the first `android.yml` run produced a signed APK.
- The Docker network subnet for `ForwardedHeaders__KnownIPNetworks__0`, and adding `notes` to SWAG's certificate and DNS (at first deploy). Done 2026-12-11: the deployment runs behind SWAG and the user confirmed it works.
- Creating the GitHub repo and granting it access to the `LogWrapper` package (P1). Done: the `v1.0.0` image build restored it on 2026-12-11.
