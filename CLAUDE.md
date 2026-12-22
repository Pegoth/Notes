# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Notes is a self-hosted, multi-user notes service: plain-text and nested-checklist notes in a local-first Vue PWA, served by a .NET 11 API on SQLite, plus an Android app (a WebView shell around the PWA) with home-screen widgets. All planned work is done and released; changes now come as separate requests.

## Docs

- `README.md`: features, running the server (Docker, reverse proxy, configuration), the web and Android apps, the text format syntax.
- `DEVELOPMENT.md`: setup, commands, tests, conventions, the Android toolchain, releases. Imported below.
- `ARCHITECTURE.md`: how it works: auth, data model, sync protocol and merge rules, the client, text formatting, the Android app. Imported below. It replaced `docs/plan.md` (the original spec, deleted on 2026-12-15) as the reference for decisions.
- `CHANGELOG.md`: one entry per release, by version stream.
- `images/`: screenshots of the features, shown in `README.md`'s feature list (`DEVELOPMENT.md`, "Documentation images").

Keep them current: a change to behaviour, configuration, commands or design updates the doc that describes it in the same commit, and a change users would notice adds its line under `## Unreleased` in `CHANGELOG.md` (`DEVELOPMENT.md`, "Versions").
- **New features are documented:** a new feature adds its bullet to `README.md`'s feature list (and its section, if it needs one), with a new image in `images/` under the bullet.
- **Images stay current:** a change to how a feature looks retakes the images that show it, under the same names. Check `README.md` for every image of that feature.

@DEVELOPMENT.md
@ARCHITECTURE.md

## Reference project

`e:\Sources\VS\CS\Watched\` is the project these conventions come from.
- Use it for guidance when a detail isn't settled: config file shapes, component markup, workflow steps, debug setup.
- This file and the docs above take precedence where they differ.
- It is read-only: never change it.

## Workflow (requested by the user)

- Run the formatting pass (`DEVELOPMENT.md`, "Formatting") at the end of every task, not after individual changes, then build, type-check and test again. Step 1 covers only the C# files changed since the task began; the full pass runs before a release. The full versions of steps 1 and 2 are the user's VS Code task "ReSharper: Full Cleanup" (`%APPDATA%\Code\User\tasks.json`), which the user's other projects share; re-read it if it changed.
- Where to commit (in the `git-commit` skill's format):
  - A new feature goes on `dev`. If `dev` doesn't exist, create it from `master` first; push `dev`.
  - A change that needs no release (docs, CI, tooling) can go on `master` directly.
- Merge `dev` into `master` and push release tags (`v*`, `android-v*`) only when the user asks for a release. Once a feature is done on `dev`, the user usually says "merge dev to master and create a new release": that is the go-ahead for all of `DEVELOPMENT.md`, "Making a release".
  - Work out what to release from the changes since the last tags: `Notes.API`, `Notes.Persistence` or `Notes.Client` → server and web app (`v*`); `Notes.Droid` → the app (`android-v*`). Tests, docs and CI alone need no release.
  - A new feature raises the minor version, fixes and small tweaks the patch version (as 1.1.1 and 1.4.1 did). Ask only when it isn't clear, for example for a breaking change.
  - Only a tag builds a release; pushing `master` builds nothing. Updating the Unraid container stays with the user.
- `DATABASE_KEY` goes only in the Unraid container template: never in `appsettings*.json`, the Dockerfile or the repo, and never in a log.

## Status

- **Released:** server and web app 1.15.0 (`v1.15.0` on `655cb36`, 2026-12-22); Android app 1.6.0 (`android-v1.6.0` on `655cb36`, 2026-12-22).
- **Production:** Unraid at the user's own domain, behind SWAG (`ForwardedHeaders` trusts the Docker network they share), with `DATABASE_KEY` since 2026-12-11. Updating the container to the 1.15.0 image is up to the user (coming from 1.10.0 or older, copy `notes.db` first: the first start converts the history, which can't be undone), and so is turning on AI apps there (`Mcp__Enabled` and `Mcp__PublicUrl` in its template).
- **In work on `dev`:** P26, passkeys (login with fingerprint, face or screen lock) and `RESET_PASSWORD`. `docs/passkeys-plan.md` holds the approved plan and its progress: read it first, and keep its Progress section current after each step.
- **Not checked yet:**
  - 1.4.1 and 1.5.0 were checked in the browser at desktop and phone sizes (1.5.0 in the built-in browser at 800 px and 375×812, also by the user), not on the phone.
  - The widget changes of app 1.4.1 (wrapped entries, code) were checked on the emulator only, with the launcher's default font.
  - Sliders and calculations (1.6.0, app 1.5.0) were checked in the built-in browser at 800 px and 375×812, and by the user on the dev stack (browser and the emulator's Debug build). The widgets' calculations are covered by the C# tests; no check on a placed widget is recorded.
  - History (1.7.0, 1.7.1) was checked in the built-in browser at desktop width and 375×812 with a second session from PowerShell, not on the phone or in the Android app.
  - Moving checklist entries on phones (1.8.0) was checked with simulated touches in Playwright at 375×812, not on the phone or in the Android app: whether a hold near the screen's edge still starts the back gesture is to be seen. `images/android-app.png` still shows the wider expand/collapse column of the cards (retaking it needs the emulator). The run of `build_deploy.yml` for `v1.8.0` wasn't checked.
  - The History buttons as icons on phones (1.8.1) were checked in Playwright at 375×812 (one row, the tooltip, the undo dialog) and 1280×860, not on the phone or in the Android app. The run of `build_deploy.yml` for `v1.8.1` wasn't checked.
  - App 1.5.1 (no built-in server) was checked on the emulator with a local Release build installed over a Debug build without a stored server: the server prompt, the "Choose a server" view, saving a server, login, sync and a widget refresh. The CI run of `android-v1.5.1` isn't checked, nor the phone, which asks for its server once after this update. The `NOTES_SERVER_URL` repository variable must stay unset, or the APK carries the address again; whether it is set wasn't checked (`gh` isn't installed).
  - The phone ran a manual-run 1.4.0 build, installed by hand, so its first self-update to a CI release asks for the system confirmation once. Whether Play Protect asks about the CI-signed APK is still to be seen.
  - Connecting AI apps (1.9.0) was checked locally: the sign-in and the tools with the official TypeScript SDK (2.5) and MCP Inspector (2.20, access token), the pages in the built-in browser at 1280×860 and 375×812 in both languages, an AI edit while the note was open in the editor, and its Undo in History. The user signed in with Claude Code (`claude mcp login`), and read, created, ticked and renamed from its sessions. Not checked: Claude and ChatGPT (they need the public server; whether ChatGPT accepts a client ID at all is open), SWAG passing on `/mcp` and `/.well-known`, and the pages on the phone and in the Android app. The run of `build_deploy.yml` for `v1.9.0` wasn't checked.
  - 1.10.0 (two-factor authentication, Settings in sections, history kept by count, text sizes) was checked with Playwright at 1280×860 and 375×812, not on the phone or in the Android app. Two-factor authentication was checked with calculated codes, not with a real authenticator app, and the AI apps' consent page wasn't tried with its code prompt. The Settings cards of the Android app were only seen with a stand-in for the app. The run of `build_deploy.yml` for `v1.10.0` wasn't checked.
  - 1.11.0 (P21, history in versions) was checked with Playwright at 1280×860 and 375×812: every kind of card, restoring and undoing in parts, offline, a second session, an interrupted download, a 1.10.0 page with an unsynced note updating itself, and 10,000 versions (25 MB in 8 s, the page open in under a second). The AI tools were checked with MCP Inspector (full, read-only, one group). Not checked: the phone, the Android app, the conversion of the production history, and the compressed download behind SWAG. The run of `build_deploy.yml` for `v1.11.0` wasn't checked.
  - 1.11.1 (texts in Settings wrap on phones) was checked with Playwright at 360, 375 and 320 px in both languages, with long names and a stand-in for the Android app, not on the phone or in the Android app. At 320 px group names still break inside words. The run of `build_deploy.yml` for `v1.11.1` wasn't checked.
  - 1.12.0 (cards of one size, the card width and height in This device) was checked with Playwright at 1280×860 and 375×812: equal cards at the defaults and at 400×120, clamping of typed values, the fields hidden in the continuous view, and the History cards. Not checked: the phone, the Android app, and the run of `build_deploy.yml` for `v1.12.0`.
  - 1.13.0 (P22, dashboards) was checked in the built-in browser at 1280×860: Settings → Dashboards and its dialog, the picker with its cog button in This device (also at 375 px in Hungarian), moving and resizing cards, gaps kept after a reload, saving and syncing the layout, a group page, a new note in a free cell, two dashboards and a size change scaling the layout, and the filter and 375 px falling back to cards. A Playwright touch context at 1024×768: a swipe on the handle doesn't move a card, a 200 ms hold does, and the move reached the other session. Offline edits on two sides are covered by the engine tests only. Not checked: a 1.12 page updating itself (protocol 4, and its full pull), the phone, the Android app, and the run of `build_deploy.yml` for `v1.13.0`.
  - 1.14.0 (the dashboard's drawer, protocol 5) was checked in the built-in browser at 1280×860: both buttons, drags from the drawer to the grid (the cards in the way move down), from the grid into the open drawer and onto the closed strip, reordering in the drawer, Esc, a new note landing in the drawer, a group page with an empty grid in Hungarian, and the drawer reaching the server. A Playwright touch context at 1024×768: a swipe on a drawer card's handle moves nothing, a hold drags it out and back. 375 px still shows the cards. Not checked: a 1.13 page updating itself to protocol 5, the phone, the Android app, and the run of `build_deploy.yml` for `v1.14.0`.
  - 1.14.1 (P23, security fixes, faster tests, a safer build) was checked with the `publish:local` build on its own database in headless Edge at 1280×860: login, cards, editor, moving a dashboard card, History, the Settings sections, the two-factor QR code, Admin, an offline start, and connecting an AI app up to the redirect with the code, all without a violation of the content security policy; `/scalar` in Development too. After a stranger's 5 wrong logins the signed-in browser could still change its password and log in again. The Android app (Debug build, emulator): login, sync, the bridge and opening a note under the policy. A manual run of `build_deploy.yml` on `dev` built the image with the secret and ran both test jobs (2026-12-22, by the user: 2m58s instead of 4m46s). Not checked: running that image, the pinned action in `android.yml`, the phone, and the policy behind SWAG.
  - 1.15.0 and app 1.6.0, links (P24): checked with Playwright at 1280×860 and with touches at 375×812, in both languages: clicks, the tooltip, the error for a text that names another site, the dialog, dragging entries beside links, and the `publish:local` build without a violation of the content security policy. On the emulator (Debug build): links in the app, and in all three widgets lines with one and with several links, taps with Notes not running, both themes, Hungarian, a site that doesn't fit in a card, and hundreds of links. Its Chrome stops at the first-run terms, so the activity starts in logcat are the evidence.
  - 1.15.0 and app 1.6.0, lost devices and login notices (P25): checked with two Playwright sessions (1280×860 and 375×812, both languages): the notice, "It was me", "Log it out" and the notice coming back, and an erase; and with the `publish:local` build, where an offline page of protocol 5 with an unsynced note updated itself and was erased, without a violation of the content security policy. On the emulator: an erase with the app open (Debug build), and one with only the widget job running (a local Release build, trimmed).
  - Not checked for 1.15.0 and app 1.6.0: the phone, the links in a Release (trimmed) build of the app, and the app updating itself from 1.5.1. Both release runs succeeded (`build_deploy.yml` 2m30s, `android.yml` 2m25s), and `notes-1.6.0.apk` is on its GitHub Release.
- **Open questions:** the default of `History:KeepVersions` (1000), to be settled with the user once real history builds up; it is configurable per server (`History__KeepVersions`). Since 1.11.0 it counts whole versions (dots), so 1000 reach further back than before.
- **Phases:** the project was built from a plan in phases, which commit messages and the notes below still name. P1–P10 (with P7.1 and P7.2) → 1.0.0; P11 → 1.1.0; P12 → 1.2.0; P13 → 1.3.0; P14 → app 1.4.0; P15 and P16 → server and web app 1.4.0, app 1.4.1; P17 → 1.5.0; P18 → 1.6.0, app 1.5.0; P19 (History) → 1.7.0, 1.7.1; P20 (AI apps) → 1.9.0; P21 (history in versions) → 1.11.0; P22 (dashboards) → 1.13.0; P23 (security fixes, faster tests, a safer build) → 1.14.1; P24 (links) and P25 (lost devices, login notices) → 1.15.0, app 1.6.0. Later changes have no phase (app 1.5.1: no built-in server; 1.8.0: moving entries on phones; 1.10.0: two-factor authentication, Settings in sections; 1.14.0: the dashboard's drawer).

## Verified in real environments

- `vite-plugin-pwa` 2.0.0 works with Vite 8's Rolldown build.
- `AddWebMessageListener` from `Xamarin.AndroidX.WebKit` 1.18 works, and `DoUpdateVisitedHistory` fires for both `pushState` and `replaceState`.
- VS Code debugs `Notes.Droid` with the .NET MAUI extension 11.0.179 through "Android app"; it needs the project in `Notes.slnx`.
- `RemoteViews.SetRemoteAdapter(id, RemoteCollectionItems)` works from C#, and the list scrolls on the Pixel launcher (Android 16).
- Standby buckets don't throttle the widget job: with a bound widget, `am set-standby-bucket link.pegoth.notes rare` leaves `get-standby-bucket` at 10 and `dumpsys jobscheduler` shows `Standby bucket: ACTIVE`. With every widget removed the job is gone and `rare` sticks (40).
- `android.yml` works on GitHub with the user's release keystore, its three secrets and `UPDATER_TOKEN`. The trimmed Release APK works: login (minting the device token over the bridge), all three widgets with their configure screens, refresh (304, then 200 after a push elsewhere), opening a note from a widget and Back, logout (signed-out widgets, both sessions removed). A Release build isn't debuggable, so `run-as` and the WebView DevTools socket don't work on it; use screenshots, logcat and `dumpsys`.
- The release tags build green, and the deploy workflow restores the `LogWrapper` packages from GitHub Packages with `GITHUB_TOKEN`.
- The local network permission works on the user's Android 17 phone: at home the app reaches the production server through its LAN address. The emulator (Android 16) doesn't enforce it, so check changes to it on the phone.
- `DATABASE_KEY` works in the Docker image on Unraid (linux-x64 loads `libsqlite3mc.so`); a downloaded `notes.db` doesn't open without the key, and DB Browser for SQLCipher opens it with the key.
- The Unraid deployment works from the PC and the phone. The Sessions list shows each device's LAN address rather than SWAG's (at home the devices reach SWAG over the LAN).
- GitHub's default branch is `master` (since 2026-12-11); PRs #1–#3 merged `dev` for the early releases.
- `::-webkit-scrollbar` rules draw an always-visible card scrollbar in the Android WebView. Chrome on Android is unchecked: the emulator's Chrome shows its first-run terms, and accepting them needs the user's OK.
- Vuetify 4.4's `VPullToRefresh` syncs without a page reload, in the app and in a Playwright touch context.
- The format bar keeps the Android keyboard open: a long-pressed word stays selected, and Bold wraps it in place.
- The self-update works on the emulator (Android 16, local Release builds, a fake releases server): the "Install unknown apps" round trip, the download through the redirect without the token, the confirmation started from `InstallResultReceiver`, the widgets after the update, and updates without the confirmation once Notes is its own installer of record. The real `UPDATER_TOKEN` works: a 1.4.0 APK from a manual run on the phone said up to date.
- The app's sync pauses with the screen off: the WebView page turns `hidden`, so the 60 s poll stops, and it syncs again after unlock (`visibilitychange`, then `OnResume`'s `syncNow`). The WebView answers `navigator.storage.persisted()` and `persist()` with false.
- `LineHeightSpan.Standard` and `LineBackgroundSpan.Standard` survive `RemoteViews`: separator lines draw at the set heights in both themes.

## Decisions and gotchas

Things learned while building it that the docs don't say.

**Server and tooling**
- Aspire 17 accepts both `WithHttpsEndpoint(9852)` and `WithHttpEndpoint(9851)` on the server without clashing with its launch profile. The Aspire CLI is `~/.dotnet/tools/aspire.cmd`.
- The persistence models live directly in `Models/`: a `Models/Notes` namespace would clash with the root `Notes` namespace.
- `gh` isn't installed on this machine; the remote is `https://github.com/Pegoth/Notes.git`.
- JSON can put a null into a non-nullable property, so `SyncService`'s checks take nullable parameters (`IsLength(string?)`, `ContainsNull()`), which ReSharper's cleanup leaves alone.
- `Timeout.InfiniteTimeSpan` is −1 ms, so `delay <= TimeSpan.Zero` is true for it: `MaintenanceService` once treated "disabled" as "due" and ran in a tight loop (`MaintenanceTests.Disabled_NeverRuns`).
- The file tools can write a `\u00A0` escape as a literal no-break space. Check new files with `grep -lP '\xC2\xA0'`.
- A running API locks its DLLs; `dotnet test Notes.API.Tests/Notes.API.Tests.csproj --artifacts-path <a scratch folder>` builds elsewhere, so the tests can run meanwhile.
- `git merge` can't read its message from stdin (`-F -` works only for `git commit`): use a file. Check that `master` is at the merge commit before tagging it: `v1.14.1` was first pushed on the old `master` by mistake; its run was cancelled and the tag moved.
- Settled with the user (P23), so don't propose them again: `DEFAULT_PASS` stays as it is, `LogWrapper` stays on GitHub Packages, the Dockerfile keeps its separate build and publish stages, the type-check keeps `--force`, and there is no lint cache.
- The MCP SDK's `WithTools<T>()` can't take schema options, so `McpSetup.WithToolsOf` registers the tools itself.
- A connection of a cloud app can be made in a test browser without leaving for its site: approve with `fetch`, then `fetch` the Authorize address with the ticket and `redirect: "manual"`.
- A SQLite command line comes with the Android SDK (`platform-tools\sqlite3`, 3.50, on PATH). A `-readonly` open of `dev.db` is safe while the API runs; a read-write open checkpoints and removes the WAL when it closes.

**Client**
- The drawer's `v-list` uses `v-model:opened="appStore.openedMenuGroups"` with `open-strategy="multiple"`: the default `"list"` strategy closes every group when an item is selected, and an active router-link item counts as selected on page load. Check the Vuetify docs (or ask the user) before replacing a Vuetify component with a hand-made one.
- VueUse 15's `useNow` has no `interval` option; pass `scheduler: callback => useIntervalFn(callback, ms)`.
- `vite.config.mts` sets `build.chunkSizeWarningLimit: 1000` (kB). The main chunk is about 717 kB (246 kB gzipped) and every page needs it, so splitting it wouldn't speed up the first load; the user chose to silence the warning. Revisit only if it nears 1 MB.
- `PasswordField` puts its eye toggle in the `append-inner` slot rather than using `append-inner-icon`, because Vuetify names a clickable input icon `"<label> appended action"` with no prop to change it. Do the same for any other clickable field icon.
- `vue-draggable-plus` declares its component props without types, so a bare boolean attribute arrives as `""` (falsy). Bind booleans explicitly (`:delay-on-touch-only="true"`).
- The editor's model is deeply reactive: `NoteEditorDialog.fieldsOf` unwraps the checklist with `toRaw`, and `ChecklistEditor` runs the tree operations on `toRaw(props.items)`, so what reaches IndexedDB holds no proxies (`DataCloneError`).
- In a `v-for` over many components, bind the same handler function to every item and let the child's event carry the id: an inline arrow is a new function on every render, so every row re-renders (with 2000 checklist entries that was most of a keystroke).
- Checklist rows have `content-visibility: auto`: without it the dialog's flex layout re-measured every row on each keystroke (about 90 ms with 2000 entries, now about 8 ms).
- Vuetify 4 puts its styles, utility classes included, in cascade layers without `!important`, so a component's scoped rule beats them (`flex-grow-1` did nothing on an element whose scoped CSS sets `flex`). Use a modifier class of the component instead.
- A template ref on a component inside `Tooltip`'s activator slot stays null; `NoteEditorDialog` finds its Close button by the `note-editor__close` class.
- Vuetify's `mobile` is anything below 1145 px, so `Tooltip` uses its long-press version in narrow desktop windows too. That version makes its menu on the first press, because a note can have thousands of links.
- `virtual:pwa-register` is a no-op stub in `bun dev` and vitest, so no service worker is registered there.

**Checking in the browser** (Playwright MCP or the built-in browser)
- Checks that need a clean emulator can start it with `-no-window -read-only -no-snapshot-save`: nothing they install or change stays in the AVD.
- To check the content security policy, collect `securitypolicyviolation` events from an init script (Playwright's `addInitScript`, CDP's `Page.addScriptToEvaluateOnNewDocument`): the dev server doesn't send the policy, so use the `publish:local` build.
- Browsers run headless, so no window opens on the user's desktop: the Playwright MCP server is set up with `--headless` (user scope, for every project), and a script that starts a browser itself passes `headless: true`. Open a visible window only when the user asks to watch.
- The Playwright MCP server can write only inside the repo; its output goes to the git-ignored `.playwright-mcp/`.
- The dev database is the repo-root `dev.db`, and browser checks change it. `admin`/`admin` holds the test data of earlier checks: a few notes (one a conflict copy), a 17-entry checklist, the nested "P7 test"; the pinned "Shopping list", "P8 offline note", "Widget wrap test" (long, nested, collapsed, multi-line and ticked entries), "P16 code text" and "P16 code list"; "P11 focus test…", "P11 indent test", "P12 format test" and an untitled note with every format ("Plain, bold, …"), "P13 separator text" and "P13 separator list"; "P18 recipe" and "P18 slider list" (sliders and calculations); and the groups Bevásárlás, Utazás (hidden from the home page) and Munka, in that order.
- Two profiles: open the second with `browser_tabs` and an `isolatedContext`, and go offline with `page.context().setOffline(true)` in `browser_run_code_unsafe`. In `bun dev`, `await import("/src/stores/notes.ts")` inside `browser_evaluate` returns the app's own store, so a check can create and edit notes directly.
- A fresh full pull: the profile's IndexedDB keeps its old copy and pulls only changes, so use `browser.newContext()` in `browser_run_code_unsafe`, log in there, and close the context afterwards.
- Note drags: `locator.dragTo` works (Sortable uses native HTML5 drag on desktop); raw `page.mouse` moves don't start one. Touch drags work through CDP `Input.dispatchTouchEvent` in a `browser.newContext({ hasTouch: true, isMobile: true })`: hold longer than the 200 ms touch delay, then move. Wait for the 1.5 s sync before closing such a context, or its edits are lost. A cancelled drag: CDP `Input.setInterceptDrags`, then `Input.dispatchDragEvent` with `dragCancel`.
- Checklist entry drags (`useTreeDrag`, pointer events): `page.mouse` moves work, and so do CDP touches without a hold, because the drag starts after 4 px.
- The "second device" for conflict checks is Windows PowerShell 5.1 (there is no `pwsh`): `Invoke-RestMethod` with `-SessionVariable` against `https://localhost:9852` works because the dev certificate is trusted; send `X-Notes-Client: 2`.
- Any rebuild gives a new `sw.js`, because `VITE_BUILD_TIME` changes the main chunk. A page load makes the browser check `sw.js` by itself; to exercise the app's own `registration.update()` (the 426 path), navigate inside the app instead. `page.context().route("**/api/Sync**", …)` can answer with a 426, because the worker doesn't handle `/api`.
- Chromium answers `navigator.storage.persist()` with false for a site that isn't installed or used often (Firefox shows a prompt). To see the persistent state in Settings, patch `StorageManager.prototype.persisted` in the page and open the page again through the app's router.
- Chromium counts a history entry for Back only when a user gesture created it: after a `pushState` from a script, Back leaves the page. Test Back with real taps or clicks.

**Android and the emulator**
- `adb` is `C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe`; `sdkmanager` and `avdmanager` need `JAVA_HOME=C:\Program Files\Android\openjdk\jdk-21.0.13.1`. Install SDK parts through the Visual Studio Installer, and ask the user first.
- The emulator is the AVD `pixel_7_pro` (Android 16). It once failed in its default GPU mode; `emulator -avd pixel_7_pro -gpu swiftshader_indirect -no-metrics` (in the background) works. Don't start or stop it while the user is using Device Manager.
- Checking the app from a script: `adb forward tcp:9229 localabstract:webview_devtools_remote_<pid>` (`adb shell pidof link.pegoth.notes`; the pid changes on every start), then CDP `Runtime.evaluate` on the page listed at `http://localhost:9229/json`. In `bun dev`, `await import("/src/stores/notes.ts")` gives the app's own store; a `publish:local` build has no such paths, so read IndexedDB (`notes-<userId>`) directly. The bun proxy on this machine rejects multi-line arguments; put a long expression in a file. Node 26's global `fetch` and `WebSocket` are enough for a small CDP script.
- `adb shell input tap` can count as a stylus and open Gboard's handwriting tutorial over the page: use `input touchscreen tap`. Stylus handwriting is off on the emulator (`settings put secure stylus_handwriting_enabled 0`). Screenshots are 1440×3120.
- `uiautomator dump` waits for the screen to go idle, so it hangs while a progress bar moves (the update download): tap by coordinates from a screenshot there, and `adb shell pkill -f uiautomator` if one is stuck.
- Cookies don't depend on the port, so the emulator's session cookie from :9853 also works on :9851. The other origin still shows the login page, because each origin caches its own session.
- This Claude app has its own `%LOCALAPPDATA%`, so its Debug builds are signed with a different `debug.keystore` than the user's VS and VS Code builds. Installing over the other key makes `-t:Install` uninstall first, which wipes the login and the placed widgets.
- Widget data: `adb shell run-as link.pegoth.notes cat files/widget-cache.json` (Debug builds), and `shared_prefs/settings.xml`, which holds the device token: don't print it. Logcat shows `Widget refresh: HTTP <status>` for each refresh.
- Placing widgets on the emulator: long-press an empty home-screen spot → Widgets → search "Notes" → tap a preview → Add. Removing one takes a held drag (`input touchscreen motionevent DOWN`, wait 1.5 s, `MOVE` in steps, `UP`) onto "Remove"; reconfigurable widgets also get "Widget settings", which pushes Remove to the left.
- The Pixel launcher sometimes drops a newly added widget with a configure screen before that screen starts: logcat shows "appWidgetId (EXTRA_APPWIDGET_ID) was not returned from the widget configuration activity" but no `START` of the app's activity, and an empty frame is left on the home screen. It's the launcher; press Home and add the widget again.
- The production server's name resolves on the home network to the Unraid box, whose nginx answers with an empty, cacheable 200 page while Notes isn't deployed, so an app pointed at it shows a blank page instead of the error view. To reach the app's server setting, take the emulator offline (`svc wifi disable`, `svc data disable`) and `adb shell pm clear link.pegoth.notes`.
- Keep the production address out of the repo (code, docs, commit messages): the repo is public (seen on 2026-12-22, so workflow runs and releases can be read from GitHub's API without a login). Release builds have no default server since 2026-12-18; the history before that still has it, which the user chose to leave.
- Testing the self-update (`DEVELOPMENT.md`): Release APKs built here are signed with this app's debug key, so they update each other. Each new test APK makes Play Protect ask "App scan recommended"; the user chose "Install without scanning" (under More details) for local test builds on the emulator.
- The emulator's only monospace font is DroidSansMono, regular face only: bold or italic code in a widget shows regular.
- Bindings: resources of type `dimen` are `ResourceConstant.Dimension.*`; `Paint.Typeface` is read-only (call `SetTypeface`); `LeadingMarginSpan.Standard` binds as `LeadingMarginSpanStandard`; the collection builder is the nested `RemoteViews.RemoteCollectionItems.Builder`; `PackageManager.PackageInfoFlags.Of(0)` is ambiguous (write `Of((PackageInfoFlagsLong)0)`); `GetString(id, args)` wants `Java.Lang.Object` arguments (wrap strings in `new Java.Lang.String(...)`).
- In a `RemoteViews` added to another one (`AddView`), a fill-in click on the root view does nothing: put it on a view inside. Rows are reused, so `RemoveAllViews` comes before `AddView`.
- `dev.db`'s older App sessions belong to the AVD's stored state (its app is logged in with one of them), so a check that logs out or erases "the emulator's session" must take the one it has just created.
- After `am force-stop` a widget's first tap can do nothing; `am kill` (with the app in the background) is the way to test a tap with Notes not running.
- A job with a network constraint needs `ACCESS_NETWORK_STATE` (API 34+), or `Schedule` throws.
