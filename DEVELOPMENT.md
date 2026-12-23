# Development

How to set up, run, test and release Notes. [ARCHITECTURE.md](ARCHITECTURE.md) explains how the pieces work; [README.md](README.md) covers running the server and using the apps.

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
  - the Android toolchain, for `Notes.Droid` (see [Android](#android)).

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
| `.github/workflows/` | `build_deploy.yml` (tests and the Docker image) and `android.yml` (the signed APK). |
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
- `bun run publish:local` (see above)

**API types:** `src/models/api.ts` is generated from the API's OpenAPI document. With the API running on https://localhost:9852, run `bun run restore:dotnet-tools` once, then `bun run generate:api`.

**Migrations:** add them from `Notes.Persistence`, whose design-time factory uses `../dev.db`:
```powershell
cd Notes.Persistence; dotnet tool exec dotnet-ef@11.0.1 --yes -- migrations add <Name>
```
(or `dotnet ef migrations add <Name>` with a global `dotnet-ef`; keep its version in line with the EF Core packages). The API applies migrations at startup. `dotnet-ef` 11.0.1 names the class `_<timestamp>_<Name>`: rename it to `<Name>` in both generated files (EF uses the `[Migration]` id, not the class name).

## Tests

**Server** (`Notes.API.Tests`, xUnit v3)
- Each test creates its own `NotesApiFactory`: the API on a temporary SQLite file, with the Development settings (so `admin` / `admin` exists) and a `TestClock` in place of `TimeProvider`, so expiry, freshness and lockout windows are tested without waiting.
  - Starting it is most of a test's time, so it is kept cheap: a plain database starts as a copy of one migrated and seeded once per test run (a database with a key, or a file the test made, starts as it is), and passwords are hashed with one iteration instead of 100,000.
  - All tests run in parallel, those of one class too (`parallelMode` in `xunit.runner.json`), so a test shares nothing with another: no static state, and no clearing of every SQLite connection pool.
- `Infrastructure/` has the helpers: `Changes` builds sync change bodies, `TestExtensions` has `Push`, `Pull` and `CreateUser`, `ConnectorExtensions` signs AI apps in (`Connect`, `CreateAccessToken`), `TwoFactorExtensions` turns two-factor authentication on and plays the authenticator app, `PasskeyExtensions` adds and uses passkeys, with `TestPasskey` as the phone that makes and answers them (its properties make wrong answers), and `McpSession` calls the tools through the SDK's own client.
- `Droid/` compiles five files of the Android app in as links, because a `net11.0` project can't reference an Android one: the text format parser (`TextFormat.cs`), the check of links (`LinkHost.cs`), the calculator (`Calc.cs`), the sharing links that the app opens (`ShareLink.cs`) and the update choice (`UpdateSelection.cs`).
- The tests use `xunit.v3.mtp-off`: plain `xunit.v3` 4.x brings Microsoft Testing Platform v2, and `dotnet test` then fails with "Testing with VSTest target is no longer supported".
- Test requests have no remote address, so all anonymous requests of one test share one rate-limit partition (10 a second, 10 logins a minute). Keep a test under 10 logins; turning two-factor authentication on or off, reauthenticating, and everything that asks for a password or a passkey count too (`factory.StoreTwoFactor()` turns two-factor authentication on without any).
- `Guid.CreateVersion7()` ids made in the same millisecond aren't ordered: sort both sides before comparing lists of ids.

**Client** (vitest, in the `node` environment)
- `fake-indexeddb` stands in for IndexedDB, so the Dexie code runs as is.
- The merge, key and tree logic is pure and tested with tables. The sync engine runs against `src/test/fakeSyncServer.ts`, an in-memory copy of the server's sync rules: keep it in step when those rules change.
- There is no `window`: code that adds global listeners must be safe to construct and stop without them.
- `src/utils/textFormat.cases.json` holds the cases both text format parsers, link checks and calculators (TypeScript and C#) are tested against. Add a case there for any rule change, not to either test. `src/sync/keys.cases.json` does the same for the sort keys of `sync/keys.ts` and the server's `SortKeys.cs`.

**CI** (`build_deploy.yml`) runs the server tests and the client's lint, type-check and tests before it builds the image.

## Conventions

### Formatting

Run the formatting pass after a change, then build, type-check and test again:
1. `jb cleanupcode`, on the C# files that changed since the task began, new ones included, separated by semicolons:
   ```powershell
   dotnet build Notes.slnx; jb cleanupcode Notes.slnx --profile='Built-in: Full Cleanup' --no-build --include='Notes.API/Program.cs;Notes.API/Utils/Extensions.cs'
   ```
   It takes under a minute, the whole solution more than two. Before a release, run it on everything: the same command without `--no-build` and `--include`. Stop the API first: a running `Notes.API` locks its DLLs, and the build fails (MSB3027).
2. `npx --yes prettier@3.10.3 --write '**/*.{js,json}' --no-error-on-unmatched-pattern` (repo root). The version is fixed so that a new one doesn't reformat files by itself, or run unseen code; raise it here and in the VS Code task together.
3. `bun run lint:fix` in `Notes.Client`. It formats the JSON in the `<i18n>` blocks too (`eslint-plugin-jsonc`).

`Notes.Client` is formatted only by ESLint: `.prettierignore` keeps prettier out (and out of `.claude/`, where Claude Code keeps the worktrees of other sessions), and it isn't in the solution, so `jb` doesn't touch it. `jb cleanupcode` moves some `[Theory]` tests above the `[Fact]`s and drops the final newline of C# files; that is expected.

### C#

- `net11.0`, nullable and implicit usings on. There is no `Directory.Build.props`, central package management, `global.json` or `.editorconfig`; the style comes from ReSharper's Full Cleanup.
- File-scoped namespaces, primary constructors, target-typed `new()`, collection expressions, expression-bodied members with `=>` on its own line, no braces around a single-statement `if`, aligned `=` in consecutive assignments, `#region` to group code, short sentence-case comments. Helpers are C# 14 `extension(...)` blocks.
- DTOs are classes with `required` properties and `{ get; set; }`, never records: `Models/Requests/<Area>/*Request`, `Models/Responses/<Area>/*Response`, nested ones in `Sub/*Data`.
- Options classes (`Models/Configs/*Config`) have nullable properties and a `Validate()`; the defaults are constants in the class that uses them.
- Get the time from the injected `TimeProvider`, never `DateTime.UtcNow`, so tests can move the clock.
- Structured logging with PascalCase placeholders; notable operations run inside `Telemetry.StartActivity(...)`.
- ReSharper knows `API`, `DB`, `ID`, `IP`, `URL` and `UI` as abbreviations (`Notes.sln.DotSettings`).

### Client

- `<script setup lang="ts">` always. Block order: template, script, script setup, style, scoped style, `<i18n locale="en">`, `<i18n locale="hu">`.
- Every text exists in **English and Hungarian**. `src/plugins/i18n.ts` holds only generic words, `errors.<code>` and page titles keyed by route path; component texts go in the component's own `<i18n>` blocks. Never put `${…}` format tags in a message: vue-i18n reads braces as placeholders.
- Pinia stores use the options syntax. Components, Vue, vue-i18n, router and Pinia APIs are auto-imported; the generated `.d.ts` files are committed.
- ESLint (`eslint-config-vuetify`): double quotes, no semicolons, no trailing commas, no space before function parentheses, attributes in alphabetical order, top-level `function` declarations.
- Never render note content with `v-html`.
- Look: Vuetify 4 defaults, MDI icons, square corners (only pills and circles are round), Roboto. Dialog footers put a destructive action on the left, then Cancel or Close, then the primary action. Toolbar buttons are icon-only with a tooltip on phones. Destructive actions go through `ConfirmDialog`, which skips itself when Ctrl, Shift, Alt or Meta is held.
- In ESLint's `unicorn/consistent-compound-words`, `userName` is a rejected local name: use `username` for locals and keep `userName` where the API's DTOs use it.

### API

- Controllers return `Task<IActionResult>`, declare every response with `[ProducesResponseType<T>]`, take `[FromQuery]`/`[FromBody]` explicitly, and end with `CancellationToken cancellationToken = default`. Errors are `ErrorResponse { code, message? }`, with the codes in `Utils/ErrorCodes.cs`.
- A required property in the sync change DTOs is a protocol change: raise `ClientProtocol` on the server and `PROTOCOL_VERSION` in `services/api.ts` together (see [ARCHITECTURE.md](ARCHITECTURE.md#client-version-and-protocol)).

### Documentation images

The screenshots in `images/` show the features in [README.md](README.md), each under the feature it shows. A new feature gets an image, and a change to a feature's look replaces the images that show it.
- **Names:** `<feature>[-<detail>][-phone].png`, such as `history.png`, `history-undo.png`, `checklist-editor-phone.png`. Settings cards are `settings-<card>.png`. Keep a name when its image is replaced, so the README needs no change.
- **Data:** a database of its own, so `dev.db` keeps the test data: start the API with the `Database` setting pointing elsewhere (`$env:Database = "C:/temp/demo.db"`) and `bun dev`, log in as `admin`, and paste `images/demo-data.js` into the page's console. Its comments list the edits the History and Admin images need. Use that data (and add to it) rather than test notes, so the images look alike.
- **Shots:** the web app at 1280×860 (Playwright, headless, or the built-in browser), English and the light theme unless the image is about the theme or the language, no mouse hover or tooltip, and the sync status green. Phone shots are 375×812 at a device scale factor of 2, in a mobile context. A single card is an element screenshot of it.
- **The bell** is empty in every image that isn't about it: a login of a second session puts a notification there, so answer it first, or take the image as a new user. The images of sharing need a second database (see the comments of `images/demo-data.js`).
- **Android shots** (`android-*.png`): the emulator (see [Android](#android)) running a Debug build against the same stack, logged in as `admin`, with the three widgets placed (Group: Work, Note: Pancakes). Take them with `adb exec-out screencap -p` (1440×3120), then scale whole screens to 750 px wide, and crop widgets out of the home screen at 0.6 (the wallpaper makes full home screens large), with `System.Drawing` in PowerShell.
- The README shows thumbnails that link to the full image: `<a href="images/x.png"><img src="images/x.png" alt="…" height="160"></a>`, all of a feature's images in one `<p>` under its bullet. They are sized by height, so a row lines up: 160 px for screenshots (three fit in a row), 90–100 px for the wide Settings cards, 260 px for the overview at the top.

## Android

### Toolchain

Install it with the Visual Studio Installer (Visual Studio 2026 → Modify → ".NET Multi-platform App UI development"), not with `dotnet workload install`:

| Component | Brings |
|---|---|
| .NET MAUI for Android | the .NET Android workload, and Visual Studio's Android SDK Manager, Device Manager and debugger |
| Android SDK setup | the platforms, build-tools, platform-tools and cmdline-tools in `C:\Program Files (x86)\Android\android-sdk` |
| OpenJDK | Microsoft OpenJDK 21 in `C:\Program Files\Android\openjdk\jdk-21.0.13.1` |

- `dotnet build` finds the SDK and the JDK through the registry, so neither `ANDROID_HOME` nor `JAVA_HOME` is needed. The SDK's own `sdkmanager` and `avdmanager` do need `JAVA_HOME`, and `sdkmanager` needs an elevated shell.
- Keep a single `adb` on `PATH` (the SDK's `platform-tools`, which also has `sqlite3`): two versions keep restarting each other's server.
- Use a phone with USB or Wi-Fi debugging, or an emulator from Visual Studio's Device Manager (an API 35+ x86_64 image). If the emulator fails in its default GPU mode, start it with `emulator -avd <name> -gpu swiftshader_indirect`.
- The .NET MAUI extension may warn that `platforms;android-37.0` is missing, because the installer leaves out its `package.xml`. The build uses it anyway.

### Running and debugging

- Debug builds load the Vite dev server (`http://localhost:9853`), so run the API and `bun dev`, and forward the ports to the device: `adb reverse tcp:9853 tcp:9853` and `adb reverse tcp:9851 tcp:9851` (the VS Code task `android: reverse`; again after the emulator restarts).
- Build, install and start: `dotnet build Notes.Droid/Notes.Droid.csproj -t:Run -f net11.0-android` (task `android: run`). Add `-p:NotesServerUrl=http://localhost:9851` to load the `publish:local` build instead, or change the server in the app's Settings.
- Native breakpoints: the launch configuration "Android app" (.NET MAUI extension). Pick the device first with ".NET MAUI: Select Android Device".
- Logs: `adb logcat -s Notes:V WebConsole:V AndroidRuntime:E` (task `android: logcat`). The page's JavaScript: `chrome://inspect` (Debug builds only; the app must be in the foreground).
- Widgets: `adb shell dumpsys appwidget` lists the placed ones, and `adb shell dumpsys jobscheduler link.pegoth.notes` shows job 1 (the periodic refresh) and job 2 (the refresh button). `adb shell cmd jobscheduler run -f link.pegoth.notes 1` runs the refresh now.
- `-t:Install` and `-t:Run` force-stop the app after installing, which cancels its jobs until a widget updates. To test what an update does, install a Release APK with `adb install -r` instead (a Debug APK keeps its assemblies outside the APK and crashes when installed that way).
- A sharing link as the browser hands it over: `adb shell "am start -a android.intent.action.VIEW -c android.intent.category.BROWSABLE -d link.pegoth.notes://open --es link 'http://localhost:9853/share#<token>'"`.
- Erasing the device (Settings → Sessions on another device) also deletes the assemblies of a Debug build, which live outside its APK, so the app no longer starts, and so does `adb shell pm clear`: uninstall it, then install it again (without the uninstall, the build believes they are still there). A Release build starts as after a fresh install.
- An APK signed with another key can't update the installed one: Android uninstalls first, which removes the login and the placed widgets. Debug builds are signed with the machine's debug keystore, CI builds with the release keystore.
- Release builds (`dotnet publish Notes.Droid/Notes.Droid.csproj -c Release -f net11.0-android`, with the signing properties of `android.yml` for a signed APK) are trimmed and not debuggable: use logcat and screenshots. They have no server unless built with `-p:NotesServerUrl=...`, so a fresh install asks for one.
- Airplane mode doesn't cut an emulator off from the PC, because `adb reverse` runs over adb. To make the server unreachable, remove the reverse (`adb reverse --remove tcp:9851`).

### Testing the self-update locally

The updater can be pointed at a fake GitHub: build Release APKs with `-p:UpdaterToken=test-token -p:UpdateApiUrl=http://localhost:9860` and rising `-p:ApplicationVersion` and `-p:ApplicationDisplayVersion`, serve `/repos/Pegoth/Notes/releases`, `/releases/assets/{id}` (a 302 redirect) and the APK from a small local server, and `adb reverse tcp:9860 tcp:9860`. A Release build can't reset its 6-hour check interval, so use Settings → Check now.

## Releases

### Versions

The version is set by hand in three places:
- the server: `<Version>` in `Notes.API/Notes.API.csproj` (reported by `GET /api/Info`);
- the web app: `version` in `Notes.Client/package.json`;
- the Android app: `ApplicationDisplayVersion` in `Notes.Droid/Notes.Droid.csproj`. Its version code is the CI run number.

A release raises only the versions of the parts it changes. The Docker image carries the web app, so a web app change raises the server's version too: the server and the web app always share one (`v*` tags). The app has its own (`android-v*` tags).

Every change users would notice adds a line under `## Unreleased` in [CHANGELOG.md](CHANGELOG.md), in the same commit, saying which parts it changes (server, web app, Android app). Docs, CI and refactoring need none.

### Making a release

Features are committed to `dev`; a release takes everything on it to `master`.
1. On `dev`, run the formatting pass on the whole solution (see [Formatting](#formatting)), raise the versions of the parts that changed, and turn `## Unreleased` into the release's entry: `## 1.6.0: server and web app (<date>)`, `## Android app 1.6.0 (<date>)`, or one entry when both have the same version. Leave an empty `## Unreleased` above it. Commit and push `dev`.
2. Merge `dev` into `master` with a merge commit (`git checkout master`, `git merge --no-ff dev`).
3. Tag the merge commit, `vX.Y.Z` and/or `android-vX.Y.Z`, and push `master` and the tags (`git push origin master vX.Y.Z`). The tags start the workflows below.
4. Update the Status section of `CLAUDE.md` (what is released and what is checked) in a commit on `master`, push it, then fast-forward `dev` to `master` and push `dev`.
5. Once `build_deploy.yml` is done, pull the new image and recreate the container. Phones get the new app from its own update check once `android.yml` is done.

### Tags and workflows

- `vX.Y.Z` runs `build_deploy.yml`: the server's and the client's tests side by side, then the image `ghcr.io/pegoth/notes:X.Y.Z` and `:latest`. A manual run tags the image with the branch name instead (never `latest`).
- `android-vX.Y.Z` runs `android.yml`: the signed `notes-X.Y.Z.apk`, uploaded as an artifact and attached to a GitHub Release. A manual run builds `notes-<csproj version>-<run>.apk` as an artifact only.
- Pushing a branch builds nothing.
- Actions of others than GitHub are pinned to a commit, with the version in a comment, because a tag can be moved to other code and these jobs hold tokens. To update one, take the commit of the new version's tag (`git ls-remote https://github.com/<owner>/<repo> 'refs/tags/v1.2.3*'`; the `^{}` line, if there is one).
- The self-update offers only tagged releases with an asset named `notes-<version>.apk`, so keep that name.

### Docker image

The image build restores `LogWrapper` with the workflow's `GITHUB_TOKEN`, so the GitHub repo must be allowed to read that package (the package's settings → "Manage Actions access"). The token is passed as a build secret (`nuget_pass`), never as a build argument, which the image's history would show. To build the image locally, pass a GitHub user, and a token that can read the package in an environment variable:
```powershell
$env:NUGET_PASS = "<token>"; docker build --build-arg NUGET_USER=<github user> --secret id=nuget_pass,env=NUGET_PASS -t notes .
```

### Android releases

`android.yml` needs these repository secrets (Settings → Secrets and variables → Actions):

| Secret or variable | What it is |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | The release keystore, base64-encoded. Without it the run fails. |
| `ANDROID_STORE_PASS`, `ANDROID_KEY_PASS` | The keystore's password (a PKCS12 store has one, so both are the same). |
| `UPDATER_TOKEN` | The GitHub token the app reads its releases with. Without it the run warns, and the APK has no updater. |
| `NOTES_SERVER_URL` (a variable, optional) | The server the app opens by default. Without it the app asks for a server on its first start. The address ends up in the APK, which anyone who can download the release can read. |

**The release keystore** is created once, outside the repo (`*.keystore` and `*.jks` are git-ignored):
1. ```powershell
   & "C:\Program Files\Android\openjdk\jdk-21.0.13.1\bin\keytool.exe" -genkeypair -v -keystore notes.keystore -alias notes -keyalg RSA -keysize 4096 -validity 36500 -storetype PKCS12
   ```
   The alias must be `notes`.
2. Keep `notes.keystore` and its password in a password manager, with a backup elsewhere. Losing either means a new signing key, and every phone must then uninstall the app, which removes its widgets.
3. Copy it as base64 into the `ANDROID_KEYSTORE_BASE64` secret:
   ```powershell
   [Convert]::ToBase64String([IO.File]::ReadAllBytes("notes.keystore")) | Set-Clipboard
   ```

**The updater token** is a fine-grained personal access token with access to this repository only and the single permission *Contents: Read-only*. CI passes it to MSBuild as the environment variable `UpdaterToken`, so it never appears on a command line, and it ends up inside the APK, where anyone with the file can read it. When it expires or is revoked, the app can't update itself: create a new token, replace the secret, and install the next APK by hand once.

## Troubleshooting

- **A fresh clone's `bun run build` fails type-check once:** type-check runs in parallel with the build that generates the `.d.ts` files. The generated files are committed, so this only happens when they are missing; run it again.
- **The dev server reloads the page, or logs "504 (Outdated Optimize Dep)":** Vite is optimizing a newly used dependency. A click in flight can be lost; the reloaded page may log `onScopeDispose()` or "Missing ref owner context" once. A clean reload doesn't.
- **"Property X was accessed during render but is not defined"** for a function that exists: hot reload compiled the template against the old script. Restart `bun dev`.
- **The Android app crashes in `MainActivity.OnCreate` with a `NullReferenceException`:** after an incremental build the compiled resource ids can differ from the installed ones, so `FindViewById` finds nothing. Run `dotnet build Notes.Droid/Notes.Droid.csproj -t:Clean -f net11.0-android`, then install again.
- **Chromium logs "Failed to load resource"** for every 4xx and 5xx response. Those are expected when testing error paths.
- **Git Bash** turns MSBuild's `/p:Name=value` into a path: write `-p:Name=value`. It also rewrites `/sdcard/...` arguments for `adb`: set `MSYS_NO_PATHCONV=1`.
- **Windows PowerShell 5.1** wraps arrays parsed by `ConvertFrom-Json` as `{"value": [...], "Count": n}` when they are serialized again; run `Remove-TypeData System.Array` first when comparing JSON.
