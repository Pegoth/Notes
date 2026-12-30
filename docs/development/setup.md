# Setting up

How to set up and run Notes for development. [Architecture](../architecture/overview.md) explains how the pieces work, and the [guide](../guide/features.md) covers running the server and using the apps.

## Prerequisites

- **.NET SDK 11** (11.0.101 or later).
- **bun** 1.4 or later. The client always uses bun, never npm; the lockfile is the text `bun.lock`.
- **The `LogWrapper` packages.** The API logs through [LogWrapper](https://github.com/Pegoth/LogWrapper), an open-source (MIT) logging library by the same author. Its [packages](https://github.com/Pegoth/LogWrapper/packages) are public on GitHub Packages (the feed `https://nuget.pkg.github.com/Pegoth/index.json`), not on nuget.org, and GitHub's NuGet feed needs a token even to read public packages. The repo has no `nuget.config`, so add the feed to your user-level NuGet config, with a GitHub token that can read packages:
  ```powershell
  dotnet nuget add source https://nuget.pkg.github.com/Pegoth/index.json -n Pegoth -u <github user> -p <token>
  ```
  (On Linux and macOS add `--store-password-in-clear-text`.)
- **Optional:**
  - the Aspire CLI 17 (`dotnet tool install -g Aspire.Cli`), to start the whole stack at once;
  - VS Code with the extensions in `.vscode/extensions.json` (Aspire, C#, Debugger for Firefox), and the .NET MAUI extension for the Android app;
  - the ReSharper command line tools (`jb`, `dotnet tool install -g JetBrains.ReSharper.GlobalTools`) for the formatting pass;
  - the Android toolchain, for `Notes.Droid` (see [Android](android.md)).

## Repository layout

| Path | What it is |
|---|---|
| `Notes.API/` | The ASP.NET Core API. In production it also serves the built web app from `wwwroot/`. |
| `Notes.Persistence/` | The EF Core model, configurations and migrations (SQLite). |
| `Notes.API.Tests/` | Server tests (xUnit v3); `Droid/` tests files linked in from the Android app. |
| `Notes.Client/` | The Vue 3 + Vuetify web app (PWA). Not in the solution; built with bun. |
| `Notes.Droid/` | The Android app: a WebView shell, the JS bridge, widgets and the self-update. |
| `Notes.Aspire/` | A development-only Aspire AppHost that starts the API and the Vite dev server. Production is built from the `Dockerfile`, not Aspire. |
| `Notes.slnx` | Every .NET project, `Notes.Droid` included (the .NET MAUI extension debugs only projects of the loaded solution). CI tests `Notes.API.Tests` alone, and the VS Code `build` task builds `Notes.Aspire`, so neither needs the Android workload. |
| `Dockerfile` | The production image: the API plus the web app. |
| `.github/workflows/` | `build_deploy.yml` (tests and the Docker image), `android.yml` (the signed APK) and `docs.yml` (the documentation site). |
| `.gitea/workflows/` | The first two again, for Gitea (see [Releases](releases.md#github-and-gitea)). |
| `docs/` | The documentation, and the site made from it (see [Documentation](documentation.md)). |
| `plans/` | The plans of features that are being worked on. The folder exists only while there is one. |
| `.vscode/` | Launch configurations and tasks for the stack and the Android app. |
| `dotnet-tools.json` | NSwag, which generates the client's API types. |

## Running locally

### The whole stack

- **VS Code:** F5 with "Aspire + Firefox". It builds `Notes.Aspire`, starts the Aspire dashboard (in a debuggable Firefox) and the stack, then opens the web app in a second Firefox with the debugger attached. It needs the Aspire CLI and the Aspire, C# and Firefox debugger extensions.
- **Command line:** `aspire run` from the repo root. On Windows run it from PowerShell: Git Bash can't run `aspire.cmd`.
- **Without Aspire:** start the API and the Vite dev server yourself:
  ```powershell
  dotnet run --project Notes.API --launch-profile https
  ```
  ```powershell
  cd Notes.Client; bun install; bun dev
  ```

Then open http://localhost:9853 and log in as `admin` / `admin`.

| What | Port |
|---|---|
| API, http / https | 9851 / 9852 |
| Vite dev server (proxies `/api`, `/mcp` and `/.well-known` to https://localhost:9852) | 9853 |
| Aspire dashboard, https / http | 17257 / 15029 |
| Firefox debugger, dashboard / web app | 6000 / 6001 |

### The Development environment

`appsettings.Development.json` makes local work easier:
- the database is `dev.db` in the repo root (git-ignored), with `admin` / `admin` seeded;
- the cookie is `notes_session`, because Chromium rejects `__Host-` cookies on `localhost`;
- the admin pages and connecting an AI app ask for the password again after 1 minute instead of 10, so the re-prompt can be tested;
- AI apps can connect (`Mcp:Enabled`), at http://localhost:9853/mcp;
- maintenance is off;
- HTTPS redirection is off, so the Android app can use plain http on :9851;
- the OpenAPI document (`/openapi/v1.json`) and the Scalar UI (`/scalar`) are mapped only here.

`dev.db` is a plain (unencrypted) SQLite file in WAL mode. To copy it, use `sqlite3 dev.db ".backup 'copy.db'"`: a plain file copy misses what is still in `dev.db-wal`.

A start with a new migration backs `dev.db` up to `backup/` in the repo root (git-ignored), as on a server (see [Migrations and backups](../architecture/server.md#migrations-and-backups)). To try a migration again, stop the API and put that copy back in the place of `dev.db`, `dev.db-wal` and `dev.db-shm`.

### Passkeys locally

Passkeys work in a browser on `http://localhost:9853` and `:9851`; one made on `localhost` works on every port. For checks without a prompt, Chromium has a virtual authenticator (CDP `WebAuthn.enable` and `WebAuthn.addVirtualAuthenticator` with `hasResidentKey`, `hasUserVerification`, `isUserVerified` and `automaticPresenceSimulation`; with `setUserVerified` false it answers like a closed prompt).

In the Android app they can't succeed with a local server, because Google can't read its `assetlinks.json`: the emulator shows only the button, the card and the error. A real check needs a phone, and a server on the internet that names the certificate of the installed build. The released APKs are always named; add the SHA-256 fingerprint of a debug or own keystore to that server's `Passkeys:AndroidCertificates` (`keytool -list -v -keystore <file>`).

### The production-like build

`bun run publish:local` (in `Notes.Client`) builds the web app into `Notes.API/wwwroot`, where the API serves it on http://localhost:9851 as in production, service worker included. That is the way to test offline behaviour and updates; the dev server registers no service worker.

After a rebuild, open pages keep running the previous build from the service worker until its "New version" prompt is accepted.

### Live updates locally

Every visible page keeps a request to `/api/Sync/Events` open, so Playwright's `networkidle` never comes: wait for an element instead. The dev server passes the messages on. `$env:Sync__SendAfterMilliseconds = "250"` before starting the API makes changes arrive sooner. Every page of a user counts towards its 30 requests a second, so a script with more than about five pages of one user gets 429s: give it more users.

### Connecting an AI app locally

Start the API and `bun dev`: the sign-in goes through the web app on :9853.
- **Claude Code:** `claude mcp add --transport http --client-id claude-code notes http://localhost:9853/mcp`, then `claude mcp login notes` in a terminal (both in the same folder). The Connect button of the Claude desktop app refuses a sign-in address that isn't https ("Couldn't sign in"), but it uses the sign-in made in the terminal. Cloud apps can't reach localhost.
- **MCP Inspector** lists and calls the tools with an access token from Settings → Connected apps:
  ```powershell
  npx @modelcontextprotocol/inspector --cli http://localhost:9853/mcp --header "Authorization: Bearer <token>" --method tools/list --strict
  ```
  `--strict` shows the schema warnings: keep it without any.
- The `publish:local` build needs `$env:Mcp__PublicUrl = "http://localhost:9851"` before starting the API, or the sign-in goes to :9853.

## Commands

**.NET** (repo root)
- Build everything: `dotnet build Notes.slnx` (includes `Notes.Droid`, which needs the Android workload).
- Server tests: `dotnet test Notes.slnx`, or `dotnet test Notes.API.Tests/Notes.API.Tests.csproj` without the Android workload.
- The API alone: `dotnet run --project Notes.API --launch-profile https`.

**Client** (`Notes.Client`)
- `bun install`, `bun dev`
- `bun run build` (type-check and Vite build), `bun run type-check`
- `bun run lint`, `bun run lint:fix`
- `bun run test` (vitest)
- `bun run publish:local` (see [The production-like build](#the-production-like-build))

**Documentation** (`docs`)
- `bun install`, `bun run docs:dev`, `bun run docs:build`, `bun run docs:preview` (see [The site](documentation.md#the-site))

**API types:** `src/models/api.ts` is generated from the API's OpenAPI document. With the API running on https://localhost:9852, run `bun run restore:dotnet-tools` once, then `bun run generate:api`.

**Migrations:** add them from `Notes.Persistence`, whose design-time factory uses `../dev.db`:
```powershell
cd Notes.Persistence; dotnet tool exec dotnet-ef@11.0.1 --yes -- migrations add <Name>
```
(or `dotnet ef migrations add <Name>` with a global `dotnet-ef`; keep its version in line with the EF Core packages). The API applies migrations at startup. `dotnet-ef` 11.0.1 names the class `_<timestamp>_<Name>`: rename it to `<Name>` in both generated files (EF uses the `[Migration]` id, not the class name).

## Troubleshooting

- **A fresh clone's `bun run build` fails type-check once:** type-check runs in parallel with the build that generates the `.d.ts` files. The generated files are committed, so this only happens when they are missing; run it again.
- **The dev server reloads the page, or logs "504 (Outdated Optimize Dep)":** Vite is optimizing a newly used dependency. A click in flight can be lost; the reloaded page may log `onScopeDispose()` or "Missing ref owner context" once. A clean reload doesn't.
- **"Property X was accessed during render but is not defined"** for a function that exists: hot reload compiled the template against the old script. Restart `bun dev`.
- **The Android app crashes in `MainActivity.OnCreate` with a `NullReferenceException`:** after an incremental build the compiled resource ids can differ from the installed ones, so `FindViewById` finds nothing. Run `dotnet build Notes.Droid/Notes.Droid.csproj -t:Clean -f net11.0-android`, then install again.
- **Chromium logs "Failed to load resource"** for every 4xx and 5xx response. Those are expected when testing error paths.
- **Git Bash** turns MSBuild's `/p:Name=value` into a path: write `-p:Name=value`. It also rewrites `/sdcard/...` arguments for `adb`: set `MSYS_NO_PATHCONV=1`.
- **Windows PowerShell 5.1** wraps arrays parsed by `ConvertFrom-Json` as `{"value": [...], "Count": n}` when they are serialized again; run `Remove-TypeData System.Array` first when comparing JSON.
