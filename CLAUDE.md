# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Notes is a self-hosted, multi-user notes service:
- plain-text and nested-checklist notes, optional groups and manual ordering;
- a .NET 11 ASP.NET Core API (`Notes.API`) backed by SQLite (`Notes.Persistence`, EF Core);
- a local-first Vue 3 + Vuetify PWA (`Notes.Client`), served by the API in production;
- an Android app (`Notes.Droid`, from P9): a WebView shell around the PWA, plus native home-screen widgets.

`Notes.Aspire` is a dev-only AppHost; production is built from the `Dockerfile`, not Aspire. `docs/plan.md` is the spec of record.

## Reference project

`e:\Sources\VS\CS\Watched\` is the project these conventions come from.
- Use it for guidance when a detail isn't settled: config file shapes, component markup, workflow steps, debug setup.
- `docs/plan.md` and this file take precedence where they differ.
- It is read-only: never change it.

## Implementation status

The plan is implemented in phases P1–P10 (`docs/plan.md` §6).

| Phase | Status |
|---|---|
| P1 Foundation | Done 2026-12-10 |
| P2 Server auth | Done 2026-12-10 |
| P3 Client auth UI | Done 2026-12-10 |
| P4 Server sync | Done 2026-12-10 |
| P5 Client data layer | Done 2026-12-10 |
| P6 Notes UI | Done 2026-12-10 |
| P7 Checklist editor | Done 2026-12-10 |
| P7.1 Notes UI changes | Done 2026-12-11 |
| P7.2 Checklist entries table and encryption at rest | Done 2026-12-11 |
| P8 PWA and offline | Done 2026-12-11 |
| P9 Android shell | Done 2026-12-11 |
| P10 Widgets and Android CI | Done 2026-12-11 |
| P11 Pins, group order, editing and input | Done 2026-12-11 |
| P12 Text formatting | Done 2026-12-12 |
| P13 Separators | Done 2026-12-12 |
| P14 App self-update | Done 2026-12-12 |
| P15 Device settings and widget wrapping | Done 2026-12-13 |
| P16 Code | Done 2026-12-13 |
| P17 Filter and device view | Done 2026-12-15 |

**Open questions:** none.

P7.1 and P7.2 were added after P7 at the user's request, P11 after 1.0.1, P12 after 1.1.1, P13 after 1.2.0, P14 after 1.3.0, P15 after 1.4.0, P16 after P15 (in the same release) and P17 after 1.4.1; their decisions are folded into `docs/plan.md` (§6 rows P7.1, P7.2, P11, P12, P13, P14, P15, P16 and P17).

**Verified risks:**
- `vite-plugin-pwa` 2.0.0 works with Vite 8's Rolldown build (P8).
- `AddWebMessageListener` from `Xamarin.AndroidX.WebKit` 1.18 works: `window.NotesNative` is injected into the server's pages and the hello round trip works (P9).
- `DoUpdateVisitedHistory` fires for both `pushState` and `replaceState` (P9). See the gotcha on scripted history entries below.
- VS Code debugs `Notes.Droid` with the .NET MAUI extension 11.0.179 through the launch configuration "Android app" (P9, plan §4.6). It needs the project in `Notes.slnx`.
- `RemoteViews.SetRemoteAdapter(id, RemoteCollectionItems)` works from C# (P10): the binding is the nested `RemoteViews.RemoteCollectionItems.Builder`, and the list scrolls on the Pixel launcher (Android 16).
- Periodic job frequency in a rarely-used standby bucket (P10): not a problem while a widget exists. A package with a bound widget has ACTIVE as its minimum bucket: `am set-standby-bucket link.pegoth.notes rare` leaves `get-standby-bucket` at 10, and `dumpsys jobscheduler` shows the job with `Standby bucket: ACTIVE`. The job only exists while widgets do, so the restricted buckets never apply to it. With every widget removed, the job is gone and `rare` sticks (40).
- `android.yml` works on GitHub (2026-12-11): the user created the release keystore and the three secrets, and the first manual run produced the signed `notes-1` artifact (19.1 MB).
- The trimmed Release APK works (`notes-1` from CI, on the emulator, 2026-12-11). Checked: the error view and the native server setting; login, which minted the device token over the bridge; all three widgets with their configure screens; refresh with a 304, then a 200 after a push from another session; opening a note from a widget, then Back; and logout, which showed the signed-out widgets and removed both sessions on the server. A Release build isn't debuggable, so `run-as` and the WebView DevTools socket don't work on it; check it with screenshots, logcat and `dumpsys`.
- The release tags work (2026-12-11): `v1.0.0` and `android-v1.0.0` on `3120a6c` both built green on GitHub. The deploy workflow restores the private `LogWrapper` package with `GITHUB_TOKEN`, without extra setup.
- The local network permission (`LocalNetwork`) works on the user's Android 17 phone (`android-v1.0.1` on `44b26df`, 2026-12-11): at home the app now reaches `notes.pegoth.link` through its LAN address. The emulator image is Android 16 (`android-36.1`), which doesn't enforce the permission, so check changes to it on the phone.
- `DATABASE_KEY` works in the Docker image (2026-12-11): the Unraid container (linux-x64, `aspnet` image) runs with the key, so `libsqlite3mc.so` loads and the key opens the database, and a DB editor without the key calls the downloaded `notes.db` "not a database file". DB Browser for SQLCipher opens the downloaded copy with the user's key.
- The Unraid deployment works (2026-12-11): the user uses the app at `https://notes.pegoth.link` from the PC and the phone, and considers the plan §8 Unraid checks done. The Sessions list shows each device's own LAN address rather than SWAG's, so `ForwardedHeaders` trusts the right proxy (at home the devices reach SWAG over the LAN, so LAN addresses are expected).
- GitHub's default branch is `master` since 2026-12-11. For 1.0.1 the user merged `dev` through PR #1 and deleted it afterwards.
- `::-webkit-scrollbar` rules draw an always-visible card scrollbar in the Android WebView (P11, on the emulator, without touching the card). Chrome on Android is unchecked: the emulator's Chrome shows its first-run terms screen, and accepting it needs the user's OK.
- Vuetify 4.4's `VPullToRefresh` syncs without a page reload, both in the app (emulator) and in a Playwright touch context (P11).
- The format bar keeps the Android keyboard open (P12, emulator): a long-pressed word stays selected, and Bold wraps it in place.
- The self-update works on the emulator (P14, Android 16, local Release builds and a fake releases server): the "Install unknown apps" round trip, the download through the redirect without the token, the system confirmation started from `InstallResultReceiver`, the widgets after the update, and updates without the confirmation once Notes is its own installer of record and holds `UPDATE_PACKAGES_WITHOUT_USER_ACTION`.
- The real `UPDATER_TOKEN` works (2026-12-12): a manual `android.yml` run on `dev` (`6e2fc9f`) built without the missing-secret warning, the APK installed over 1.3.0 on the user's phone, showed 1.4.0, and "Check now" against the real GitHub API said up to date.
- The app's sync already pauses with the screen off (P15, emulator): the WebView page turns `hidden` as soon as the screen goes off, so the SPA's 60 s poll stops (no sync request in 150 s), and it syncs again right after unlock (`visibilitychange`, then `OnResume`'s `syncNow`). The WebView answers `navigator.storage.persisted()` and `persist()` with false.
- `LineHeightSpan.Standard` and `LineBackgroundSpan.Standard` survive RemoteViews (P13, emulator): the All widget's cards draw separator lines with them, at the set heights, in both themes.

**Next step:** P17 (the notes toolbar's Filter field with its matches highlighted on the cards, the Notes view select moved to Settings → This device, and the cards' Edit button shown only while "Open notes only with Editor button" is on) was released as SPA and server 1.5.0: merged into `master` (`35d5778`) and tagged `v1.5.0` on 2026-12-15, at the user's request, with no app release (nothing in the app changed). It was checked in the built-in browser at 800 px and 375×812, where the user also checked it, not on the phone. Updating the Unraid container to the 1.5.0 image is up to the user. Before that, checklist entries were made one line of text (24 px) apart on the cards and in the editor, like the lines of a text note (they were 40 px apart on touch screens and in the editor). The user asked for it after 1.4.0, and it was released as SPA and server 1.4.1: merged into `master` (`2671b6c`) and tagged `v1.4.1` on 2026-12-13, at the user's request, with no app release (nothing in the app changed). It was checked in the browser (desktop and phone sizes), not on the phone. P15 (the "This device" setting for opening notes, the space used in the Sync card, wrapped checklist lines in the widgets) and P16 (inline code and code blocks with a Copy button) were merged into `master` (`2d1f15a`) and tagged `v1.4.0` (SPA and server) and `android-v1.4.1` (app) on 2026-12-13, at the user's request. Their widget changes were checked on the emulator only, with the launcher's default font. The phone runs a manual-run 1.4.0, so 1.4.1 is its first real self-update: it asks for confirmation once (1.4.0 was installed by hand), and whether Play Protect asks for the CI-signed APK is still to be seen. P14 (the app's self-update, app 1.4.0) was merged into `master` (`7e5b482`) and tagged `android-v1.4.0` on 2026-12-12. P13 (1.3.0) was merged into `master` (`89cb797`) and tagged `v1.3.0` and `android-v1.3.0` on 2026-12-12. The server runs on Unraid at `https://notes.pegoth.link` with `DATABASE_KEY` since 2026-12-11.

**Workflow** (requested by the user):
- Run the formatting pass (see Commands) at the end of every task, not after individual changes.
- Where to commit (in the `git-commit` skill's format):
  - A new feature goes on `dev`. If `dev` doesn't exist, create it from `master` first; push `dev`.
  - A change that needs no release (docs, CI, tooling) can go on `master` directly.
- Merging `dev` into `master` and pushing release tags (`v*`, `android-v*`) are up to the user. Only a tag builds a release; pushing `master` builds nothing.

**Decisions and gotchas** (things learned that the plan doesn't say)
- Aspire 17 accepts both `WithHttpsEndpoint(9852)` and `WithHttpEndpoint(9851)` on the server without clashing with its launch profile (verified in P1).
- The Aspire CLI is `~/.dotnet/tools/aspire.cmd`. Git Bash can't run it, so run `aspire run` from PowerShell.
- `dotnet-ef` 11.0.1 named the migration class `_<timestamp>_Initial`. It was renamed to `Initial` in both migration files; EF uses the `[Migration]` attribute id, not the class name. Check this on every new migration.
- The persistence models live directly in `Models/`. A `Models/Notes` namespace would clash with the root `Notes` namespace.
- The drawer's `v-list` uses `v-model:opened="appStore.openedMenuGroups"` with `open-strategy="multiple"`. The default `"list"` strategy closes every group when an item is selected, and an active router-link item counts as selected on page load. Check the Vuetify docs (or ask the user) before replacing a Vuetify component with a hand-made one.
- On a fresh clone, `bun run build` can fail type-check once if the generated `.d.ts` files are missing, because type-check runs in parallel with the build that generates them. The generated files (`auto-imports.d.ts`, `components.d.ts`, `typed-router.d.ts`, `.eslintrc-auto-import.json`) are committed, so CI doesn't hit this.
- The Playwright MCP server can write only inside the repo. Its output goes to `.playwright-mcp/`, which is git-ignored.
- The Docker image runs as `$APP_UID` (1654), so the `/data` volume on Unraid must be writable by that user. Either `chown 1654` the appdata folder, or run the container as `--user 99:100` with the folder owned by `nobody:users`.
- `gh` isn't installed on this machine; the remote is `https://github.com/Pegoth/Notes.git`.
- `xunit.v3` 4.x brings Microsoft Testing Platform v2, and then `dotnet test` fails with "Testing with VSTest target is no longer supported". The tests use `xunit.v3.mtp-off` instead, which needs no `global.json`.
- Anything cached in a session (user name, `IsAdmin`, `ReauthenticatedAt`, the session itself) must change through `ISessionService` (`Revoke`, `Reauthenticate`) or be followed by `ISessionService.InvalidateCache()`. Otherwise the change shows up only after the 60 s cache expires.
- EF Core opens SQLite connections with foreign keys on, so `ExecuteDeleteAsync` on sessions or users cascades in the database (child device sessions, a user's data). A test covers the device-session case.
- `WidgetController` must not derive from `ControllerWithUserBase`. That base's `[Authorize]` (the `Session` default policy) would be combined with the `Device` policy.
- MVC adds an implicit `[Required]` to non-nullable reference properties, and it also rejects empty strings. The sync change DTOs opt out with `[ValidateNever]` (allowed on classes), and `SyncService` validates them itself. JSON can still put a null into a non-nullable property, so its checks take nullable parameters (`IsLength(string?)`, `ContainsNull()`), which ReSharper's cleanup leaves alone.
- Sync validation is a little stricter than plan §2.7 first said, and the user accepted it: a checklist entry id can't be `Guid.Empty`. A null checklist entry or a null `children` list rejects only that change (`Rejected`, `Invalid`). Only a null array or a null change fails the whole push with 400.
- The server applies a no-op change (an update identical to the server row, or a delete of a tombstone) only when its base revision matches. With an outdated base it returns `Conflict`. The client's echo check (plan §3.7) catches the identical update. For deletes, the user decided that P5's merge treats "deleted on both sides" as done: when the local record and the server entity are both deleted, take the server tombstone and clear `dirty`, without another push.
- EF's `Database.BeginTransactionAsync()` is `BEGIN IMMEDIATE` on SQLite (a write lock). For a read snapshot use `BeginDeferredTransactionAsync` (`Utils/Extensions.cs`). EF creates the database in WAL mode.
- `Guid.CreateVersion7()` ids made in the same millisecond aren't ordered. Sort both sides before comparing id lists in tests.
- TestServer requests have no remote IP, so all anonymous requests in one test share a single per-IP rate-limit partition (10/s, and the `login` policy's 10/min). Keep a test under 10 logins.
- P3 added `MeResponse.freshUntil` (plan §2.6), so the client can colour the Admin menu item without a request. `ISessionService.GetFreshUntil` is the one place that adds the reauthentication window.
- VueUse 15's `useNow` has no `interval` option; pass `scheduler: callback => useIntervalFn(callback, ms)`.
- ESLint's `unicorn/consistent-compound-words` rejects local names like `userName`; use `username` for locals and keep `userName` only where the API's DTOs use it.
- Clear a Vuetify form by bumping its `:key`, not by emptying the fields: validation is async and re-shows "required" errors after `resetValidation()`.
- `vite.config.mts` sets `build.chunkSizeWarningLimit: 1000` (kB). The main chunk is about 694 kB (239 kB gzipped) since P5 added Dexie and the sync code (717 kB, 246 kB gzipped, after P11), and every page needs it, so splitting it wouldn't speed up the first load. The user chose to silence the warning instead. Revisit only if the main chunk nears 1 MB.
- `PasswordField` puts its eye toggle in the `append-inner` slot rather than using `append-inner-icon`, because Vuetify names a clickable input icon `"<label> appended action"` and has no prop to change that. Do the same for any other clickable field icon.
- In `bun dev`, Vite sometimes reloads the page after optimizing a new dependency, which loses a click in flight; re-check before calling it a bug.
- Chromium logs every 4xx/5xx response as a console "Failed to load resource" error. During Playwright checks those are expected; look for other errors.
- The dev database is the repo-root `dev.db`; Playwright checks change it. The seeded `admin`/`admin` was left as is after P3. After the P6 check, `admin` holds a few test notes (one a conflict copy), a 17-entry checklist and the group "Utazás"; P7 added the nested checklist "P7 test". P11 pinned "Shopping list" and "P8 offline note", added the notes "P11 focus test…" and "P11 indent test" and the groups "Bevásárlás" and "Munka", and hid "Utazás"; the group order is Bevásárlás, Utazás, Munka. P12 added the formatted checklist "P12 format test" and an untitled text note with every format (first line "Plain, bold, …"), which the emulator's Single note widget shows. P13 added the text note "P13 separator text" and the checklist "P13 separator list" (separators nested, with children, ticked, inside a format and inside a multi-line entry). P15 added the pinned checklist "Widget wrap test" (long, nested, collapsed, multi-line and ticked entries). P16 added the pinned text note "P16 code text" and checklist "P16 code list" (inline code, blocks, a nested ticked block), which the emulator's All widget shows first; its Single note widget shows "P16 code text".
- Two-profile Playwright checks: open the second profile with `browser_tabs` and an `isolatedContext`, and go offline with `page.context().setOffline(true)` in `browser_run_code_unsafe`. In `bun dev`, `await import("/src/stores/notes.ts")` inside `browser_evaluate` returns the app's own module instance, so it can create and edit notes directly.
- Playwright drags of the notes grid (the plan §9 risk "vue-draggable-plus inside a CSS grid with touch" was checked in P6 and works): `locator.dragTo` works (Sortable uses native HTML5 drag on desktop); raw `page.mouse` moves don't start it. Touch drags work through CDP `Input.dispatchTouchEvent` in a `browser.newContext({ hasTouch: true, isMobile: true })`: hold longer than the 200 ms touch delay, then move. Wait for the 1.5 s sync before closing such a context, or its edits are lost.
- The "second device" for conflict checks is Windows PowerShell 5.1 (there is no `pwsh`): `Invoke-RestMethod` with `-SessionVariable` against `https://localhost:9852` works because the dev certificate is trusted; send `X-Notes-Client: 1`.
- `vue-draggable-plus` declares its component props without types, so a bare boolean attribute arrives as `""` (falsy). Bind booleans explicitly (`:delay-on-touch-only="true"`); without that the 200 ms delay applied to mouse drags too.
- Vuetify overlays have `closeOnBack` on by default: on Back they cancel the navigation and close themselves. A dialog the route opens and closes (the note editor) needs `:close-on-back="false"`.
- `Timeout.InfiniteTimeSpan` is −1 ms, so `delay <= TimeSpan.Zero` is true for it. `MaintenanceService` treated "disabled" as "due" and ran in a tight loop in Development and in every test host until P6 fixed it (`MaintenanceTests.Disabled_NeverRuns`).
- After new dependencies are added, the first `bun dev` page load can log "504 (Outdated Optimize Dep)" while Vite re-optimizes and reloads; it isn't an app error.
- Vitest runs in the `node` environment, which has no `window`: code that adds global listeners must be safe to construct and stop without them (see `SyncEngine.start`/`stop`). The engine tests drive it through `test/fakeSyncServer.ts`, so they need no `document` either as long as they don't call `start()`.
- `jb cleanupcode` moves some `[Theory]` test methods above the `[Fact]`s and drops the final newline in C# files; that is expected formatting churn.
- IndexedDB can't store Vue proxies (`DataCloneError`). The editor's model is deeply reactive, so anything written from it must be plain: `NoteEditorDialog.fieldsOf` unwraps the checklist with `toRaw`, and `ChecklistEditor` runs the tree operations on `toRaw(props.items)`, so the new trees it hands over hold no proxies.
- In a `v-for` over many components, bind the same handler function to every item (let the child's event carry the id). An inline arrow is a new function on every render, so every row re-renders; with 2000 checklist entries that was most of a keystroke.
- Checklist rows have `content-visibility: auto`. Without it, the scrollable dialog's flex layout re-measured every row on each keystroke: about 90 ms with 2000 entries, now about 8 ms.
- Vite's hot reload can leave a component's template compiled against the old script: "Property X was accessed during render but is not defined on instance" for a function that does exist. Restart `bun dev` before debugging it.
- Playwright drags of checklist entries (`useTreeDrag`, pointer events): `page.mouse` moves work, and so do CDP `Input.dispatchTouchEvent` touches without a hold, because the drag starts after 4 px of movement.
- Sortable (bundled by vue-draggable-plus) ends a native drag the same way for `drop` and `dragend`, and puts that event in `originalEvent` (missing from the typings). A `dragend` there means the browser cancelled the drag (Esc, or a release outside the grid); `NotesGrid.isCancelled` relies on it. To test it in Playwright, use CDP `Input.setInterceptDrags`, then `Input.dispatchDragEvent` with `dragCancel`.
- `textToChecklist` treats a line as a continuation of the previous entry when it is indented at least 4 spaces past that entry's own line (its actual leading spaces, not 2·depth). This keeps over-indented hand-written lines converting as before.
- `ChecklistPreview` renders 100 rows at a time and adds more when an IntersectionObserver sentinel comes into view. A 2000-entry card otherwise added about 380 ms to the notes page on `publish:local`; now about 40 ms.
- When Vite re-optimizes dependencies in `bun dev`, the reloaded page can log "onScopeDispose() is called when there is no active effect scope" and "Missing ref owner context". A clean reload doesn't; they aren't app errors.
- A SQLite command line comes with the Android SDK: `C:\Program Files (x86)\Android\android-sdk\platform-tools\sqlite3` (3.50, on PATH since P9). Copy `dev.db` with `sqlite3 dev.db ".backup '<file>'"`: a plain file copy misses what is still in `dev.db-wal`. A `-readonly` open is safe while the API runs; a read-write open checkpoints and removes the WAL when it closes.
- Checking a fresh full pull in the browser: the Playwright profile's IndexedDB keeps its old copy and only pulls changes, so use `browser.newContext()` in `browser_run_code_unsafe` and log in there. Close that context afterwards.
- Windows PowerShell 5.1 wraps arrays parsed by `ConvertFrom-Json` as `{"value": [...], "Count": n}` when they are serialized again. Run `Remove-TypeData System.Array` first when comparing JSON in PowerShell.
- Git Bash turns MSBuild's `/p:Name=value` into a path; write `-p:Name=value`.
- After `publish:local`, open pages and new tabs on :9851 keep running the previous build from the service worker until its reload prompt is accepted (or the worker is unregistered). Accept the prompt before checking a new build.
- Any rebuild gives a new `sw.js`, because `VITE_BUILD_TIME` changes the main chunk. A page load makes the browser check `sw.js` by itself; to exercise the app's own `registration.update()` (the 426 path), navigate inside the app instead. `page.context().route("**/api/Sync**", …)` can answer with a 426: the worker doesn't handle `/api`, so the route sees those requests.
- Chromium (Playwright included) answers `navigator.storage.persist()` with false for a site that isn't installed or used often; Firefox shows a prompt. To see the persistent state in Settings, patch `StorageManager.prototype.persisted` in the page and open the page again through the app's router.
- `virtual:pwa-register` is a no-op stub in `bun dev` and vitest, so nothing is registered there.
- Wrong or missing database keys only show when a table is read (`SQLITE_NOTADB`, 26); `PRAGMA key` itself always succeeds. `DatabaseEncryption` uses unpooled connections, because an idle pooled connection blocks the `journal_mode` switch the rekey needs.
- Android toolchain (plan §4.6): `adb` is `C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe` (37.0.1). `dotnet build` finds the SDK and the JDK through the registry; `sdkmanager` and `avdmanager` need `JAVA_HOME=C:\Program Files\Android\openjdk\jdk-21.0.13.1`, and `sdkmanager` needs elevation. Install SDK parts through the Visual Studio Installer, and ask the user first.
- The .NET MAUI extension warns that `platforms;android-37.0` is missing. The VS Installer put that platform in without its `package.xml`, so `sdkmanager` doesn't list it, but the build uses it. Ignore the warning.
- The emulator (AVD `pixel_7_pro`, Android 16) once failed in its default GPU mode; `emulator -avd pixel_7_pro -gpu swiftshader_indirect -no-metrics` (run in the background) works. Don't start or stop it while the user is using Device Manager.
- Checking the app from a script: `adb forward tcp:9229 localabstract:webview_devtools_remote_<pid>` (`adb shell pidof link.pegoth.notes`; the pid changes on every start), then CDP `Runtime.evaluate` on the page listed at `http://localhost:9229/json`. In `bun dev`, `await import("/src/stores/notes.ts")` gives the app's own store; a `publish:local` build has no such paths, so read IndexedDB (`notes-<userId>`) directly. The bun proxy on this machine rejects multi-line arguments; put a long expression in a file. Node 26's global `fetch` and `WebSocket` are enough for a small CDP script (no package).
- `adb shell input tap` can count as a stylus and open Gboard's handwriting tutorial over the page. Use `input touchscreen tap`; stylus handwriting is off on the emulator now (`settings put secure stylus_handwriting_enabled 0`). Screenshots are 1440×3120. Git Bash rewrites `/sdcard/...` arguments: set `MSYS_NO_PATHCONV=1`.
- Airplane mode doesn't cut the emulator off from the PC's servers, because `adb reverse` runs over the adb connection. Simulate an unreachable server with `adb reverse --remove tcp:9851`, and restore it afterwards.
- Chromium counts a history entry for Back only when a user gesture created it: after a `pushState` from a script (CDP, or code that runs without a tap) `webView.CanGoBack()` stays false and Back leaves the app. Test Back with real taps.
- Cookies don't depend on the port, so the emulator's session cookie from :9853 also works on :9851. The other origin still shows the login page, because each origin caches its own session.
- Android resources of type `dimen` are `ResourceConstant.Dimension.*` in C#, not `Dimen`. `Paint.Typeface` is read-only in the bindings; call `SetTypeface`.
- `PackageManager.PackageInfoFlags.Of(0)` is ambiguous in the .NET bindings; write `Of((PackageInfoFlagsLong)0)`. `GetString(id, args)` wants `Java.Lang.Object` arguments: wrap strings in `new Java.Lang.String(...)`.
- A running `Notes.API` locks its DLLs, so `jb cleanupcode Notes.slnx` (which builds) fails with MSB3027 and exit code 4. Stop the API before the formatting pass.
- `RemoteViews` layouts refuse a plain `View` ("Error inflating"): the widget dividers are empty `FrameLayout`s. `LeadingMarginSpan.Standard` binds as `LeadingMarginSpanStandard`, and the collection builder is the nested `RemoteViews.RemoteCollectionItems.Builder`.
- A job with a network constraint needs `ACCESS_NETWORK_STATE` (API 34+), or `Schedule` throws.
- A force-stop cancels the app's jobs and PendingIntents. The system then re-sends `APPWIDGET_UPDATE`, whose `OnUpdate` schedules the job again; an app update goes through `PackageReplacedReceiver`.
- The Debug `-t:Install`/`-t:Run` runs `am force-stop` right after installing, so the job is missing until a widget updates. To test what an update does, install with `adb install -r <apk>` instead, but only a Release APK: a Debug APK leaves its assemblies to Fast Deployment, so after `adb install -r` the app loads the old ones and crashes on start ("no Java peer type found"). `-t:Install` puts it right.
- This Claude app has its own `%LOCALAPPDATA%`, so its Debug builds are signed with a different `debug.keystore` than the user's VS/VS Code builds. Installing over the other key makes `-t:Install` uninstall first (`INSTALL_FAILED_UPDATE_INCOMPATIBLE`), which wipes the login and the placed widgets.
- Inspect the widget data with `adb shell run-as link.pegoth.notes cat files/widget-cache.json` (and `shared_prefs/settings.xml`, which holds the device token: don't print it). `adb shell cmd jobscheduler run -f link.pegoth.notes 1` forces the periodic job; logcat shows `Widget refresh: HTTP <status>`.
- The WebView's DevTools socket is listed only while the app is in the foreground.
- Back after a widget opened a note: Chromium skips history entries a script pushed without a user gesture (`openNote` arrives over the bridge), even after later taps, so `CanGoBack()` stayed false and Back left the app with the dialog open. The SPA reports the dialog with `noteDialog {open}`, and `MainActivity` then registers its Back callback and sends `back`, which closes the dialog through `closeNoteDialog`.
- Placing widgets on the emulator: long-press an empty home-screen spot → Widgets → search "Notes" → tap a preview → Add. Removing one takes a held drag (`input touchscreen motionevent DOWN`, wait 1.5 s, `MOVE` in steps, `UP`) onto "Remove"; reconfigurable widgets also get "Widget settings", which pushes Remove to the left.
- The Pixel launcher sometimes drops a newly added widget with a configure screen before that screen starts: logcat shows "appWidgetId (EXTRA_APPWIDGET_ID) was not returned from the widget configuration activity", but no `START` of the app's activity, and an empty frame is left on the home screen. It's the launcher, not the app; press Home and add the widget again.
- Android 17 blocks apps that target API 37 (ours does) from the local network until they hold the runtime permission `ACCESS_LOCAL_NETWORK`, and a blocked TCP connection times out instead of failing. At home `notes.pegoth.link` resolves to the LAN address 192.168.1.194, so before the fix the app showed the error view and Settings said "net_http_request_timedout", while Chrome on the same phone worked. `LocalNetwork` asks for the permission only when the server's host resolves to a local address. The permission must not be declared or requested by an app targeting below 37.
- `VPullToRefresh` (Vuetify 4.4) also reacts to mouse drags, finds its scroll parents only when it mounts, and checks only the first one's `scrollTop`. `NotesView` therefore disables it unless the pointer is coarse, during a note drag, and when a touch starts in card content that is scrolled down. `overscroll-behavior-y: contain` on the scroll area keeps the browser's own pull-to-reload off.
- Vuetify 4's focus trap (`focusTrap.js`) listens for Tab on the document and ignores `defaultPrevented`, so it moved the focus again after the editor's own Tab handling. A handler that takes Tab inside a dialog must also call `stopPropagation()` (`NoteEditorDialog.claimTab`, `ChecklistRow`).
- Vuetify 4 puts its styles, utility classes included, in cascade layers without `!important`, so a component's own scoped rule beats them: `flex-grow-1` did nothing on an element whose scoped CSS sets `flex`. Use a modifier class of the component instead.
- A template ref on a component inside the `Tooltip` component's activator slot stays null. `NoteEditorDialog` finds its Close button by the `note-editor__close` class instead.
- A required field in the sync DTOs needs a new protocol: raise `ClientProtocol` on the server and `PROTOCOL_VERSION` in `services/api.ts` together. P11 first raised only the server's, and every sync got 426.
- Old groups get their sort key from `GroupKeyBackfill` at startup (after `MigrateAsync`), not from SQL in the migration: SQLite's `NOCASE` folds only ASCII, so accented names would sort differently from the alphabetical menu the clients showed. It keys only groups whose key is empty and leaves their revisions alone; clients pull everything once because Dexie v2 deletes the cursor.
- `notes.pegoth.link` resolves on the home network to the Unraid box, whose nginx answers with an empty, cacheable 200 page while Notes isn't deployed. An app left on the default server URL then shows a blank page instead of the error view. To reach the app's server setting, take the emulator offline (`svc wifi disable`, `svc data disable`) and `adb shell pm clear link.pegoth.notes` (the blank page is cached), so the error view and its Settings button appear.
- Testing the self-update (P14) needs no GitHub: build Release APKs (they are signed with this app's debug key, so they update each other) with `-p:UpdaterToken=test-token -p:UpdateApiUrl=http://localhost:9860` and rising `-p:ApplicationVersion`/`-p:ApplicationDisplayVersion`, serve `/repos/Pegoth/Notes/releases`, `/releases/assets/{id}` (a 302) and the file from a small Node server, and `adb reverse tcp:9860 tcp:9860`. Each new test APK makes Play Protect ask "App scan recommended" before it installs; the user chose "Install without scanning" (under More details) for local test builds on the emulator. A Release build can't be `run-as`, so `LastUpdateCheck` (6 h) can't be reset; use Settings → "Check now".
- `uiautomator dump` waits for the screen to go idle, so it hangs while a progress bar moves (the update download). Tap by coordinates from a screenshot there, and `adb shell pkill -f uiautomator` if one is stuck.
- The emulator's only monospace font is DroidSansMono, regular face only: bold or italic code in a widget shows regular whatever the span order (the WebView fakes bold itself).
- The trimmed Release app shows .NET's exception messages as resource keys (`net_http_message_not_success_statuscode_reason`, `net_http_request_timedout`). Don't show `e.Message` of an `HttpClient` failure to the user without mapping it.
## Commands

**.NET (repo root)**
- Build everything: `dotnet build Notes.slnx` (includes `Notes.Droid`, which needs the `android` workload)
- Run the server tests: `dotnet test Notes.slnx` (each test starts the API on its own temporary SQLite file)
- Run the API alone: `dotnet run --project Notes.API --launch-profile https` (https://localhost:9852, http://localhost:9851)
- Add an EF migration from `Notes.Persistence`, because the design-time factory in `NotesDbContext.cs` uses `../dev.db`: `dotnet ef migrations add <Name>`. Without a global `dotnet-ef`, use `dotnet tool exec dotnet-ef@11.0.1 --yes -- migrations add <Name>`, keeping the version in line with the EF Core packages.
- Migrations are applied automatically on API startup (`MigrateAsync` in `Program.cs`).

**Client (`Notes.Client`, always use bun)**
- `bun install`, `bun dev` (Vite on port 9853, proxies `/api` to https://localhost:9852)
- `bun run build` (vue-tsc type-check + Vite build), `bun run type-check`, `bun run lint`, `bun run lint:fix`, `bun run test` (vitest)
- `bun run publish:local` builds the client into `Notes.API/wwwroot`, for testing the production-like setup on http://localhost:9851.
- Regenerate API types: `bun run restore:dotnet-tools` once, then `bun run generate:api`. The API must be running on https://localhost:9852, because NSwag reads `/openapi/v1.json`.

**Formatting pass**
1. `jb cleanupcode Notes.slnx --profile='Built-in: Full Cleanup'` (covers `Notes.Droid` since P9). Stop the API first.
2. `npx --yes prettier@latest --write '**/*.{js,json}' --no-error-on-unmatched-pattern` (repo root)
3. `bun run lint:fix` in `Notes.Client`
4. Build, type-check and test again.

Steps 1 and 2 are the user's VS Code task "ReSharper: Full Cleanup" (`%APPDATA%\Code\User\tasks.json`); re-read it if it changed. `Notes.Client` is formatted only by ESLint: `.prettierignore` keeps prettier out of it, and it isn't in `Notes.slnx`, so `jb` doesn't touch it either.

**Whole stack**
- VS Code F5 "Aspire + Firefox" (`.vscode/launch.json`) needs the Aspire VS Code extension, the Aspire CLI and the Debugger for Firefox extension. The dashboard's Firefox uses debugger port 6000 and the client's uses 6001.
- Without VS Code: `aspire run` from the repo root (PowerShell).

**Android (`Notes.Droid`, plan §4.6)**
- Needs the API running and a device or emulator. Debug loads the Vite dev server (`http://localhost:9853`), so run `bun dev` too; `-p:NotesServerUrl=http://localhost:9851` (or the app's Settings) uses the `publish:local` build instead.
- `adb reverse tcp:9853 tcp:9853` and `adb reverse tcp:9851 tcp:9851` (VS Code task `android: reverse`; redo it after the emulator restarts).
- Build, install and start: `dotnet build Notes.Droid/Notes.Droid.csproj -t:Run -f net11.0-android` (task `android: run`).
- Debug: launch configuration "Android app" (.NET MAUI extension; pick the device first with ".NET MAUI: Select Android Device").
- Logs: `adb logcat -s Notes:V WebConsole:V AndroidRuntime:E` (task `android: logcat`). WebView JavaScript: `chrome://inspect`.
- `Notes.Droid` is in `Notes.slnx`, because the .NET MAUI extension debugs only projects of the loaded solution. CI tests `Notes.API.Tests` alone, and the VS Code `build` task (the Aspire preLaunchTask) builds `Notes.Aspire`, so neither builds the Android app.
- Release build: `dotnet publish Notes.Droid/Notes.Droid.csproj -c Release -f net11.0-android`, with the signing properties of `.github/workflows/android.yml` for a signed APK.
- Widgets: `adb shell dumpsys appwidget` lists the placed ones; `adb shell dumpsys jobscheduler link.pegoth.notes` shows job 1 (periodic) and job 2 (the refresh button).

## Configuration

- `Database` is the SQLite file path and must end in `.db`. In Development it is `../dev.db`, the repo-root `dev.db`; in Docker it is `/data/notes.db`.
- `DEFAULT_USER` / `DEFAULT_PASS` seed an admin when the `Users` table is empty. Development uses `admin` / `admin`.
- `DATABASE_KEY` (optional) encrypts the database file with SQLite3MC in the SQLCipher 4 format; empty means a plain file (Development, the tests, `dev.db`). On startup `DatabaseEncryption.Prepare` encrypts a plain file in place once a key is set, and stops with "wrong or missing DATABASE_KEY" when the file opens neither way (plan §2.3).
  - Set it only in the Unraid container template. Never put it in `appsettings*.json`, the Dockerfile or the repo, and never log it.
  - The key must be backed up apart from the data: without it the database is lost.
  - The SQLite build is `SQLite3MC.PCLRaw.bundle` with `Microsoft.EntityFrameworkCore.Sqlite.Core`. Never add `Microsoft.EntityFrameworkCore.Sqlite` or another SQLitePCLRaw bundle: two bundles must not be mixed.
- `Auth` holds the cookie name, session lifetimes, the reauthentication window, the session cache and login lockout settings (plan §2.3). Development uses the cookie name `notes_session` and a 1-minute reauthentication window.
- `ForwardedHeaders:KnownProxies` / `KnownIPNetworks` list the trusted reverse proxies. In production this is the Docker network shared with SWAG.
- `Maintenance` has `IntervalInMinutes`, `KeepDeletedForDays` and `Disable`. It is disabled in Development.
- `OpenTelemetry:Endpoint` and `OpenTelemetry:Protocol` set the OTLP target. Without them the exporter uses the standard `OTEL_*` variables, which Aspire injects locally.
- Logging uses `LogWrapper`, configured by `LogSettings`. It comes from the private GitHub NuGet feed `nuget.pkg.github.com/Pegoth`, which is why the Docker build needs `NUGET_USER` and `NUGET_PASS`. The GitHub repo must be granted access to the package ("Manage Actions access").

## Architecture

**Server**
- Controllers return `Task<IActionResult>`, declare every response with `[ProducesResponseType<T>]`, and end with `CancellationToken cancellationToken = default`. Every error body is `ErrorResponse { code, message? }`. For the 404, 405 and 415 that ASP.NET answers without a body on `/api`, `UseStatusCodePages` in `Program.cs` writes one (`NotFound` for 404, `InvalidRequest` otherwise).
- Enums are serialized as strings: `JsonStringEnumConverter` is registered in both `AddJsonOptions` and `ConfigureHttpJsonOptions`, and the OpenAPI generator reads the latter. The OpenAPI schema transformer sets `additionalProperties: false` and maps integer and floating-point types to `integer` and `number`. It leaves enums alone.
- `ClientProtocol` (`Utils/`) holds the `X-Notes-Client` protocol versions reported by `GET /api/Info`.
- Auth (plan §2.5):
  - `SessionAuthenticationHandler` is registered as two schemes: `Session` (the cookie, web and app sessions) and `Device` (`Authorization: Device <token>`, widget sessions). Policies: `Session` (the default), `Device`, and `Admin`, which adds `IsAdmin` and `FreshSessionRequirement`.
  - The default scheme is the policy scheme `SessionOrDevice`, which picks `Device` or `Session` by the Authorization header. `UseAuthentication` runs it before the rate limiter, so widget requests count per user. It grants nothing: each policy authenticates again with its own scheme, so a device token still gets 401 outside `/api/Widget`.
  - `JsonAuthorizationResultHandler` turns failures into 401 `Unauthorized`, 403 `ReauthenticationRequired` (only freshness missing) or 403 `Forbidden`.
  - `ClientHeaderMiddleware` runs before authentication and requires `X-Notes-Client` on every `/api` request except GET, HEAD and device-token requests.
  - `SessionService` (singleton) creates, validates, caches and revokes sessions and writes the cookie. Every password check goes through `PasswordService.Check`, which applies the per-username lockout of `LoginThrottleService`.
  - Controllers that need a user derive from `Controllers/Base/ControllerWithUserBase`, which carries `[Authorize]` and provides `UserId`, `SessionId`, `SessionKind` and `Error(status, code, message)`. Error codes are constants in `Utils/ErrorCodes.cs`.
- Sync (plan §2.7):
  - `ISyncService` (scoped) runs pulls in a deferred transaction and pushes in an immediate one; `SyncController` only checks the batch size and null changes. The limits are constants on `SyncService`.
  - `Utils/SyncMaps.cs` holds the sync projections of groups and notes and the checklist conversions: `ToItemData(note)` builds the tree from the loaded `NoteDbo.Entries`, `ToEntries` flattens a tree into rows. `WidgetController` has its own note projection, because the widget DTOs differ; it shares only `SyncMaps.ToItemData`.
  - Checklist entries are rows of `NoteEntries` (plan §2.4), keyed `(NoteId, Id)`, with `ParentId` and `Position`. Load them with `.Include(n => n.Entries)` wherever a note is mapped, including tracked notes a push changes: the push results are built before `SaveChanges`. `SyncService.SetEntries` updates rows in place, adds new ones, then removes the rest from `note.Entries` (EF deletes the orphans).
  - `WidgetController` (Device policy) serves `GET /api/Widget` with the sync revision as its ETag. It lists pinned notes first, then by key, and groups by key (P11).
  - Groups have a `SortKey` (validated like a note's) and `HiddenFromHome`; notes have `Pinned` (P11). These fields are required in the change DTOs, which is why the protocol is 2.
  - `MaintenanceService` also purges old tombstones and raises `PurgedRevision`.
  - Tests build change bodies with `Infrastructure/Changes.cs` and call `Push`/`Pull`/`CreateUser` from `TestExtensions`.
- Get the current time from the injected `TimeProvider`, never `DateTime.UtcNow`, so tests can move the clock.
- Hosting:
  - The API serves the built SPA from `wwwroot`. `/assets/*` is cached for a year and marked immutable; everything else is `no-cache`.
  - Any extensionless path outside `/api`, `/scalar` and `/openapi` falls back to `index.html`.
  - OpenAPI and Scalar are mapped only in Development.
  - HTTPS redirection is off in Development, so the Android app can use plain http.

**EF Core rules that bite** (`NotesDbContext`, `Program.cs`, `Configurations/`)
- Queries are **NoTracking by default**. Use `.AsTracking()` for entities you modify, or `ExecuteUpdateAsync`/`ExecuteDeleteAsync`.
- `MultipleCollectionIncludeWarning` throws, and split queries are on globally.
- Every `DateTime` is stored as a fixed-width UTC ISO string: a convention in `ConfigureConventions` applies `DateTimeStringConverter`. Always store UTC.
- The `NoteEntries` parent FK `(NoteId, ParentId)` is `ClientNoAction`: an EF-side cascade could delete an entry that was moved out of a removed parent before the change tracker saw the move. EF orders the commands across the self-reference itself; `ChecklistEntryTests` covers the reshapes.
- EF's SQLite `DropColumn` rebuilds the table with `PRAGMA foreign_keys = 0`, outside the migration's transaction (EF warns at startup). For a plain column use `migrationBuilder.Sql("ALTER TABLE ... DROP COLUMN ...")` instead, as the `NoteEntries` migration does.
- `StateStorage` is a key/value table; use `GetStateValue`/`SetStateValue`. `SetStateValue` does not save.

**Client**
- Routing is file-based (`src/pages`), with typed routes in `typed-router.d.ts`. Components and APIs are auto-imported; the `.d.ts` files are generated but committed.
- The app is always hosted at the root of its domain (`createWebHistory("/")`), because of the service-worker scope and the cookie path.
- UI text must exist in both **`en` and `hu`**. `src/plugins/i18n.ts` holds only generic words, `errors.<code>` and page titles keyed by route path. Component strings go in the component's own `<i18n>` blocks.
- Destructive actions go through `ConfirmDialog`, which skips the dialog when Ctrl, Shift, Alt or Meta is held.
- API calls go through `useApi()` (`services/api.ts`), never a separate axios instance. Its interceptor reports every failure itself (alert, `ReauthDialog`, login redirect) and rejects with `ApiError`, so callers only `try/finally` their loading state. Mark requests the user didn't start with `{ background: true }` so a network error raises no alert. Plan §3.9 "Details settled in P3" has the rules.
- Routes are public with `definePage({ meta: { public: true } })` and admin-only with `meta: { admin: true }`; everything else needs the cached session (`stores/session.ts`). Use `getLoginRedirect` from `@/router` for `?redirect=` values.
- `PasswordField` and `UserNameField` hold the input rules shared with the server (lengths, control characters).
- Local-first data (plan §3.7, §3.8):
  - Each user has a Dexie database `notes-<userId>` (`db/database.ts`). All local edits go through its helpers, which `stores/notes` wraps; components read `notesStore.liveNotes`/`liveGroups` (kept current by Dexie `liveQuery`) or use `db/useLiveQuery`.
  - `stores/sync` owns the one `SyncEngine` (`sync/engine.ts`). `App.vue` starts it when the session has a user and stops it when the session is cleared; the login page starts it before redirecting. Logout runs `finalSync()` and then `deleteLocalData()`.
  - The merge logic is pure (`sync/merge.ts`, `textMerge.ts`, `checklistMerge.ts`, `keys.ts`) and covered by vitest tables. Engine scenarios run against `test/fakeSyncServer.ts`, which mirrors the server's §2.7 rules; keep it in step when the server rules change.
  - `ApiError` lives in `services/apiError.ts` so the sync code doesn't load `api.ts`; `useApi().syncApi` makes background requests.
- Notes UI (plan §3.3–§3.5 and its "Details settled in P6"):
  - `NotesView` (toolbar, `NotesGrid`, `NoteEditorDialog`) is shared by `index.vue` and `groups/[id].vue`.
  - The editor follows the `note` query through `composables/useNoteDialog.ts` (`open`, `openNew`, `close`); use it rather than pushing the query by hand, so Back keeps closing the dialog.
  - `NotesGrid` keeps a local copy of the list for the drag library and computes the dropped note's key with `keyForDrop`.
  - P7.1 (plan §3.4, §3.5): the view mode (`card` or `continuous`) is `appStore.notesView`, persisted per device and chosen in Settings → This device (in the notes toolbar until P17). Continuous is one full-width column of `NoteCard`s with `full`. Cards scroll instead of cutting off, open the editor only through their Edit button, and clicking a checklist entry's text on a card ticks it (not while text is selected). The editor toolbar order is title, group, type, Delete, Close; Settings shows Groups first.
  - Checklist ↔ text conversion writes `[ ] `/`[x] ` before every entry and indents an entry's further lines 4 spaces past its marker, so multi-line entries survive the round trip.
  - P11 (plan §3.3–§3.6): `NotesView` renders pinned and other notes as two `NotesGrid`s, so a drag stays in its section, and `keyForDrop` gets that section's order. Pinning is the editor's Pin button and keeps the key. The home page shows `notesStore.homeNotes` (notes outside hidden groups). `VPullToRefresh` around the grids syncs. A click on a card opens the editor unless the device's setting `appStore.openWithEditOnly` (Settings → This device, `SettingsDevice.vue`, P15) is on; until it is saved it starts on below 600 px, as P11's rule was. Since P17 the card's Edit button is there only while the setting is on, and a card with no title, pin or Edit button has no header row.
  - Filter (P17, plan §3.4): `NotesView` filters the page's notes with `noteMatches` from `utils/noteSearch.ts` (folded text, every word, exact or a few typing errors from a word's start), 150 ms after typing; nothing is stored, and a group change empties it. Matching notes stay whole and in order. `NotesGrid` provides the terms (`composables/useHighlight.ts`), and `HighlightedText`, `FormattedText`, `CodeBlock` and the plain entries of `ChecklistPreview` mark the matches from `findMatches` (`.search-match` in `styles/site.css`); outside the grids (the editor's preview) nothing is marked. `liveGroups` follow the groups' `sortKey`, which `SettingsGroups` sets by drag; it also hides groups from the home page.
  - Editor focus (P11): new notes start in the title; Tab in the title goes to the body (or the first checklist entry, `ChecklistEditor.focusFirst`), Shift+Tab there goes to Close; Shift+Tab in the body, or on a root checklist entry (`focus-title`), goes to the title. In a checklist Tab and Shift+Tab run `indentItem`/`outdentItem` (`utils/checklistTree.ts`).
- Text formatting (plan §3.11, P12):
  - The tags are text in `text` and the entry texts; nothing on the server or in sync knows about them.
  - Two parsers, `utils/textFormat.ts` and `Notes.Droid/Formatting/TextFormat.cs`, must stay in step: both are held to `utils/textFormat.cases.json`, which `Notes.API.Tests` runs against a linked copy of `TextFormat.cs`. Add a case there for any rule change. Both match names with `[A-Za-z]` and sizes with `[0-4]`, never the `i` flag or `\d`, whose Unicode rules differ between JavaScript and .NET.
  - `FormattedText` draws the runs; `ChecklistPreview` skips it for entries without `${`. `NoteFormatBar` acts on the body textarea that last had the focus, through `toggleFormat` and `applyEdit` (`utils/formatEdit.ts`, with `execCommand` so Ctrl+Z undoes). `textToChecklist` balances formats per entry.
  - Never put the tags in i18n messages: vue-i18n reads `{…}` as a placeholder. `FormatHelpDialog` builds them in its script.
  - Code (P16): `${code}` pairs with the next `${/code}`, and the tags and separators between them are text; with both tags alone on their lines the pair is a block (`FormatPair.block`, `FormatRun.code` "inline" or "block"). `CodeBlock` draws a block with its Copy button (VueUse `useClipboard` with `legacy: true`). `toggleFormat` returns `undefined` where a button does nothing (a format inside code). `textToChecklist` and `checklistToText` keep code lines as typed in one entry.
  - Separators (P13): a line of three or more hyphens and nothing else, as typed, is a run of its own (`separator: true`). `FormattedText` draws it as a full-width `inline-block` so it keeps its line, `ChecklistPreview` draws a separator entry without its checkbox, and `.format-separator` (`styles/site.css`) holds the colour. Use `hasFormatting` (tags or `---`), not `hasFormatTags`, to decide whether text needs `FormattedText`.
- Checklists (plan §3.6 and its "Details settled in P7"):
  - `utils/checklistTree.ts` holds every tree operation. They never change their input: each returns a new tree that shares the untouched subtrees. Its vitest tables freeze their fixtures to check that.
  - `ChecklistEditor` hands every change to `NoteEditorDialog` as a new tree (`update:items` → `setFields`). `ChecklistPreview` on the cards writes with `notesStore.updateNote(id, note => …)`, computed from the stored record.
  - `ChecklistCheckbox` and `ChecklistChevron` are shared by the editor rows and the card preview and own their labels; the parent sizes them.
  - `composables/useTreeDrag.ts` drags entries with pointer events and projects the drop with `projectDrop`; `utils/caret.ts` tells whether the caret is on a textarea's first or last visual line.
- PWA (plan §3.10 and its "Details settled in P8"):
  - `services/pwa.ts` owns the service worker: `startServiceWorker()` (called from `main.ts`), `needRefresh` and `applyUpdate()` for `ReloadPrompt`, and `updateOutdatedClient()` for the 426 handler in `api.ts`.
  - `services/storage.ts` holds the `storage.persist` state that the login page requests and the Settings Sync card shows.
  - The icons in `public/` were rendered once from `favicon.svg`; nothing generates them during the build.
  - `/api` is never cached by the worker; the local database holds the data.

**Android app** (`Notes.Droid`, plan §4 and its "Details settled in" P9, P10, P11 and P12)
- A plain platform `Activity` (no AndroidX besides `Xamarin.AndroidX.WebKit`). `MainActivity` (single-task) hosts the WebView: insets (system bars, cutout, IME) and a status-bar strip in the app bar colour, predictive Back through `OnBackInvokedDispatcher` (registered while the WebView can go back or the SPA reports an open note dialog), the native error view, the theme and language the SPA reports, and the widget intents (`noteId`/`groupId` extras: the page's address on a cold start, `openNote`/`openGroup` over the bridge once it is connected).
- `LocalNetwork` decides whether the server needs `ACCESS_LOCAL_NETWORK` (Android 17, a host that resolves to a private, link-local or unique local address, or a `.local` name). `MainActivity` asks before loading such a server and shows the error view with the permission text when it is refused; `SettingsActivity` asks before its `/api/Info` check.
- `AppSettings` (private SharedPreferences) holds the server URL (default from the `NotesServerUrl` assembly metadata), the theme, the language, the widget refresh interval, the device token with its session id, and each Group/Note widget's target. `SettingsActivity` changes the server URL after checking `/api/Info`; `ChangeServerUrlAsync` also forgets the token and clears the widget cache.
- `Bridge/NativeBridge` is the `WebMessageListener` behind `window.NotesNative`. Messages are JSON with a `type` (`Bridge/BridgeMessages.cs`, serialized with the source-generated `NotesJsonContext`, because Release is trimmed) and are handled one at a time off the UI thread. Keep it in step with `Notes.Client/src/services/native.ts`.
- Widgets (`Widgets/`): `AllNotesWidget`, `GroupWidget` and `SingleNoteWidget` share `NotesWidgetProviderBase`, which renders from the cache through `WidgetRenderer` and never touches the network. They keep the data's order (pinned notes first, groups in their manual order); the All widget leaves out hidden groups' notes, and pinned cards show `ic_widget_pin` (P11). Text and entries are drawn with their formats (`AppendRuns`, P12); an entry's wrapped lines and further paragraphs start under its text (P15: `LeadingMarginSpan.Standard(first, rest)` with the box measured at `@dimen/widget_text_size`, and a `TypefaceSpan` on the box so the launcher's font can't change its width); the caps count shown characters, and `GetHeadline` strips the tags. A separator (P13) is drawn with paragraph spans in a card (`AppendSeparator`) and as its own `widget_separator` row in the Single widget. Code (P16) is monospace and tinted (`Palette.Code`): a block is a full-width band in a card's text, tinted behind its characters in an entry, and a tinted row in the Single widget (`BlockTint`). `WidgetCache` is `files/widget-cache.json` (`source` App or Server, `pending`, the data). The configure activities share `WidgetConfigureActivityBase` and list groups or notes from the cache.
- Refresh (`Work/`): `WidgetScheduler` keeps the persisted periodic job 1 while any widget exists and the refresh isn't off, and the refresh button schedules the one-shot job 2. `WidgetRefreshJob` calls `GET /api/Widget` with the device token and the ETag; a 401 forgets the token, shows the signed-out state and sends `deviceTokenInvalid`. `PackageReplacedReceiver` reschedules and redraws after an update.
- Self-update (`Update/`, P14, plan §4.7): `UpdateFlow` (owned by `MainActivity`, run from `OnResume`) checks every 6 hours through `UpdateChecker` (GitHub releases API, with the `UpdaterToken` assembly metadata; no token, no updater), offers what `UpdateSelection.Pick` chooses, asks for "Install unknown apps", and has `UpdateInstaller` stream the APK into a `PackageInstaller` session, whose result goes to `InstallResultReceiver`. `UpdateSelection.cs` is pure and linked into `Notes.API.Tests`, like `TextFormat.cs`. Settings' "Check now" hands a found update to `MainActivity` through `UpdateChecker.Offer`.
- Every activity, widget provider, receiver and job has an explicit Java `Name` under `link.pegoth.notes.*`; never rename one. `ApplicationId` `link.pegoth.notes` is permanent.
- Native strings are in `Resources/values/strings.xml` and `values-hu/strings.xml`; every string needs both.
- SPA side: `services/native.ts` (`isNativeApp`, `nativeInfo`, `startNative()` from `main.ts`, `getNativeInfo()` for the login page, `notifyLoggedIn`, `clearNativeDeviceToken` on logout, `setWidgetRefresh`, `openNativeSettings`) and the Settings card `SettingsAndroid.vue`, shown only inside the app. `native.ts` also sends the `snapshot` 1 s after the local data changes, mints the device token (`ensureDeviceToken`: after the hello, after a login, on `syncNow` and on `deviceTokenInvalid`), opens what a widget asks for (`openNoteDialog`) and reports the note dialog for Back (`noteDialog`/`back`).

**Deployment:** `build_deploy.yml` runs the server and client tests, then builds the Docker image and pushes it to ghcr.io, on tags like `v1.2.0` (tagged `1.2.0` and `latest`) or a manual run (tagged with the branch name). Production runs at `https://notes.pegoth.link` on Unraid, behind SWAG, which the user configures manually (plan §5). `android.yml` builds the signed APK on `android-v*` tags or a manual run, uploads it as an artifact and, on a tag, attaches it to a Release (plan §5). The APK is named by its version: `notes-1.2.0.apk` from the tag `android-v1.2.0`, `notes-1.2.0-<run>.apk` from a manual run (the version from `Notes.Droid.csproj`). Since P14 it also needs the `UPDATER_TOKEN` secret (a fine-grained token, Contents: Read-only on this repo only), which it passes as the environment variable `UpdaterToken`; without it the APK can't update itself. The app's self-update offers only these tagged releases, so the asset name must stay `notes-<version>.apk`.

**Versions** are set by hand in three places, all 1.0.0 at the first release: the server's `<Version>` in `Notes.API.csproj` (`/api/Info` reports it), the client's `package.json`, and the app's `ApplicationDisplayVersion` in `Notes.Droid.csproj`. The app's version code is the CI run number. A change to one part only raises that part's version: P14 (Android only) made the app 1.4.0 and left the server and the SPA at 1.3.0. P15 made the SPA and the server 1.4.0 (the Docker image carries the SPA) and the app 1.4.1. A change to the SPA alone raises the SPA and the server together and is tagged `v*` only, as 1.1.1, 1.4.1 and 1.5.0 (P17) were (SPA and server 1.4.1 are not app 1.4.1).
