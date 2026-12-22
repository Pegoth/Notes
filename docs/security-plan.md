# P23: Security fixes, faster tests and a safer build (server and web app 1.14.1)

## Context

The project check found no way to read or change someone else's notes, but several weak spots around login, the admin API, logging, the Docker build and CI. It also showed that the server tests take 40 s where 16 s is possible. This plan carries out the items the user agreed to.

**Decided by the user**
- Admins can't change themselves through the admin API. Changing *other* admins needs no extra password: two-factor is proof enough.
- `DEFAULT_PASS` stays as it is.
- LogWrapper stays on GitHub Packages (which needs a login even for public packages), with the token as a build secret.
- The Dockerfile keeps its separate build and publish stages.
- Left out: the `vitest` config, the lint cache, all new features. The type-check keeps `--force`.

There is no database migration and no sync protocol change.

## Plan handling

As with P19–P22:
- This plan goes into the repo as `docs/security-plan.md`, with a pointer under "In progress" in `CLAUDE.md`'s Status, so a later session can continue it.
- Its Progress section (done, next, commits, decisions made on the way, checked, not checked, open items) is brought up to date after each sub-phase.
- Work is committed and pushed to `dev`, one commit per sub-phase, named `(P23.n)`. Each commit updates the docs and the `## Unreleased` lines it affects.
- At the release, what is left of its decisions is folded into the docs, then the file and the pointer are deleted. The release waits until the user asks for it. The version is probably 1.14.1.

## Sub-phases

### P23.0 Plan in the repo
- `docs/security-plan.md` and the pointer in `CLAUDE.md`.
- **Headless browser in every future session:**
  - The setting: the `playwright` MCP server in the user's Claude Code settings (`~/.claude.json`, user scope) is the only Playwright setup on this machine (checked: every project in `E:\Sources` and the desktop app's own config), so this covers all projects. **It is outside the repo.** Replace it through the CLI, not by editing the file, which running sessions also write to:
    ```
    claude mcp remove playwright -s user
    claude mcp add playwright -s user -- npx @playwright/mcp@latest --browser msedge --headless
    ```
    Sessions that are already open keep the old setting until they are restarted.
  - The rule, for scripts that start a browser themselves: `CLAUDE.md`, "Checking in the browser", and `DEVELOPMENT.md`, "Documentation images" (Shots): always headless; a visible window only when the user asks to watch.
  - Claude's memory for this project: the note about closing the Playwright browser gets the same rule and its reason. Closing the browser afterwards still applies.
  - Check: `claude mcp get playwright` shows `--headless`, and that exact command, started from a script, opens a page and takes a screenshot without a window.
- Commit and push `dev`.

### P23.1 Faster server tests
- `Notes.API.Tests/Infrastructure/NotesApiFactory.cs`, `DisposeAsync`: replace `SqliteConnection.ClearAllPools()` with `ClearPool` on a connection made from `DatabaseEncryption.GetConnectionString(DatabasePath, databaseKey)`, so a test closes only its own connections.
- `Notes.API.Tests.csproj`: `<ServerGarbageCollection>true</ServerGarbageCollection>`, `<TieredPGO>false</TieredPGO>`, and copy a new `xunit.runner.json` with `"parallelMode": "all"` to the output.
- Docs: `DEVELOPMENT.md`, "Tests".

### P23.2 Admins can't change themselves
- `Notes.API/Controllers/AdminController.cs`
  - `UpdateUser`: after the existing `CheckAdminRemoval` (so `LastAdmin` is still reported first), any change to `id == UserId` returns `SelfError()`.
  - `ResetPassword`: `id == UserId` returns `SelfError()`; the branch that deletes the own cookie goes away.
  - Reword `SelfError()` to cover every change, and the XML comments.
- The admin page needs no change: its buttons are already disabled for your own row.
- Tests: extend `AdminTests.LastAdminAndSelfGuards` with name, password and `isAdmin: true`, also after a code-only reauthentication.
- Docs: `ARCHITECTURE.md`, "Admin guards".

### P23.3 Lockout and login limits
**Count before checking** (`LoginThrottleService`)
- Replace `IsLockedOut` + `RecordFailure` with one `TryStart(key, out retryAfter)`, which checks and counts under the same lock. `Reset` on success stays. Used by `PasswordService.Check`, `TwoFactorService.Check` and `CheckSetup`.
- A right password still must not reset the count of wrong codes.

**Separate counts.** `PasswordService.Check` and the two `TwoFactorService` checks get the source of the attempt:

| Attempt from | Counted per |
|---|---|
| a signed-in session (reauthentication, name, password, two-factor), or a known device at login | user (one count for all of them) |
| anything else at login | user name (codes: user), as today |

The prefixes of the new keys are lower case, so they can't equal a normalized user name.

**Known devices** (new singleton `Services/KnownDeviceService.cs`)
- After a complete login (code included), the response sets a cookie holding an HMAC-SHA256 of the user id. It is compared with `CryptographicOperations.FixedTimeEquals`.
- The key is created once and kept in `StateStorage` (new `StateKeys` entry), the way `ConnectorKeys.LoadAsync` does it, and is loaded at startup.
- One cookie per user, its name derived from `ISessionService.CookieName`, so several users can share a browser and no new setting is needed. Same options as the session cookie, for 365 days.
- `SessionAuthenticationHandler` also sets it when it renews a session, so devices already signed in become known after the update.
- Logout keeps it. It grants nothing except the count of failures that the user's own devices share.
- **Accepted limit:** during an attack, a brand-new device can still be blocked.

**IPv6** (`Utils/Extensions.cs`)
- New `GetRateLimitAddress()`: IPv4 as it is, IPv6 cut to its /64. Used by the anonymous and login limits in `Program.cs` and the OAuth limit in `Utils/ConnectorSetup.cs`. `GetClientIpAddress()` stays for the Sessions list.

**Tests**
- A stranger's 5 failures block neither a signed-in session nor a login from a known device.
- Known devices and sessions together are locked out after 5 failures.
- A forged cookie, or another user's, counts as unknown.
- The cookie survives logout, and an existing session gets one on renewal.
- 10 parallel wrong logins: exactly 5 are checked.
- Addresses of one /64 share the limit; another /64 doesn't.
- The existing lockout tests keep passing unchanged.

**Docs:** `ARCHITECTURE.md` (Login, Lockout, Rate limits, Cookie), `README.md` (`Auth:MaxFailedLogins`, rate limits).

### P23.4 Login log
- `Notes.API/Controllers/AuthController.cs`, `Login`: the two failure messages log the user id, or say that the user name is unknown, plus the IP address. Never what was typed.
- Test: a login with a made-up name containing a line break leaves no trace of that name in the log.

### P23.5 Content security policy
- `Notes.API/Program.cs`, the security headers:
  ```
  default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'
  ```
- In Development, `/scalar` keeps today's policy, because it uses inline scripts.
- Tests: the header on the web app and on `/api`.
- Docs: `README.md` (reverse proxy check), `ARCHITECTURE.md` (pipeline).

### P23.6 Dashboard position check
- `Notes.API/Services/SyncService.cs`: `item.X > change.Columns - item.Width` instead of the sum, which overflows.
- Test: X and Width at `int.MaxValue` are rejected.

### P23.7 Docker and CI
- `Dockerfile`
  - `NUGET_PASS` is no longer an `ARG`. One `RUN --mount=type=secret,id=nuget_pass,required=true` adds the source (reading the password from `/run/secrets/nuget_pass`), restores, and removes the source again, so no layer holds the token. `NUGET_USER` stays an argument.
  - `dotnet build` without `-o /app/build`, then `dotnet publish --no-build`. With `-o`, publish doesn't find the build's files (tested; about 12 s → 6 s, same files as a plain publish).
- `.dockerignore`: `**/*.db`, `**/*.db-*`, `**/*.db.*`.
- `.github/workflows/build_deploy.yml`
  - Pass the token through `secrets:` instead of `build-args:`.
  - Split `test` into `test-server` and `test-client`, which run in parallel; the image job needs both.
- Pin `softprops/action-gh-release`, `oven-sh/setup-bun` and `docker/*` to full commit IDs with the version in a comment, looked up when editing. GitHub's own `actions/*` stay on tags.
- Docs: `DEVELOPMENT.md` ("Docker image": local build with `--secret id=nuget_pass,env=NUGET_PASS`; "Tags and workflows").

### P23.8 Tooling
- Pin prettier to `3.10.3` in `DEVELOPMENT.md` and in the VS Code task "ReSharper: Full Cleanup" (`%APPDATA%\Code\User\tasks.json`). **That file is outside the repo and shared by the user's other projects**; only the version text changes.
- **Lint of the `<i18n>` blocks** (`Notes.Client/eslint.config.js`): replace `@intlify/eslint-plugin-vue-i18n` with `eslint-plugin-jsonc`.
  - The old plugin has no rules turned on and no formatting rules at all, and it brings in the vulnerable `parse5`. Tested: `.vue` files are linted and fixed the same without it, the block order included (that comes from `eslint-plugin-vue`), but the JSON inside `<i18n>` isn't formatted either way.
  - `eslint-plugin-jsonc` does format it, and is already installed through `eslint-config-vuetify`; it becomes a direct dev dependency. Rules for `**/*.vue`: `indent` 2, `quotes`, `quote-props`, `comma-dangle` never, `comma-style`, `key-spacing`, `object-curly-newline`, `object-property-newline`, `no-dupe-keys`. Tested: they repair a messy block, and none of today's 73 `.vue` files needs a change.
  - Check: `bun run lint:fix` on a `.vue` file with a messy template, script and `<i18n>` block fixes all three; `bun audit` no longer lists `parse5`.
- `DEVELOPMENT.md` ("Formatting", "Making a release") and `CLAUDE.md` ("Workflow"): after a task, ReSharper formats only the C# files changed since the task began, new ones included (`--no-build --include=…`, after a build). The full pass runs before a release.

### P23.9 Final checks
- The browser and emulator checks and the full pass below.
- `CLAUDE.md`: P23 in the list of phases, what was and wasn't checked in Status, and anything learned in "Decisions and gotchas".

## Verification

1. **Per sub-phase:** its new tests, then the whole server suite. The tests in the scratch copy that reproduce the problems (`SecurityProofs.cs`) are the starting point; each new test must fail on the old code.
2. **Test speed:** three full `dotnet test` runs, all passing, at about 16 s.
3. **Browser**, with the `publish:local` build on its own database, so `dev.db` stays untouched. No pop-up windows: a script drives Edge headless through the installed Playwright (tested: screenshots, phone size, touch), or the app's built-in browser pane is used:
   - login, cards, editor, dashboard drag, history, settings, the two-factor QR code, admin, offline start, and connecting an AI app, all without policy errors;
   - `/scalar` in Development;
   - 5 wrong logins in a second browser profile, while the first can still log in and change its password.
4. **Android emulator:** a Debug build against `http://localhost:9851`: login, sync, the bridge (Settings shows the "Android app" card), opening a note. Only if the user isn't using the emulator.
5. **End:** full formatting pass, build, type-check, lint, client and server tests, `bun audit`; push `dev`.

**Can't be checked here:** the Docker image build, because Docker isn't running and it needs a token. After the push, the user can start `build_deploy.yml` by hand on `dev`; it publishes an image tagged `dev`, not `latest`. The pinned action in `android.yml` only runs with the next Android release.

## Progress

- **Done:** P23.0 to P23.9 (2026-12-22). Everything is on `dev`.
- **Next:** the release, when the user asks for it (probably 1.14.1).
- **Commits:** 91f5db4 (P23.0), c3883ae (P23.1), 41f291a (P23.2), d95312c (P23.3), bfd15c0 (P23.4), 18a1565 (P23.5), da06723 (P23.6), 505def9 (P23.7), 7d6977f (P23.8), and the commit of P23.9.
- **Decisions made on the way:**
  - P23.3: known devices and signed-in sessions share one count per user, instead of one each. With a count each, someone who once knew the password could collect device cookies and multiply their guesses at a two-factor code. The cookie therefore needs no device id.
- **Checked:** in a scratch copy before the plan: the test speed, the content security policy in the browser, `dotnet publish --no-build`, linting `<i18n>` blocks with `eslint-plugin-jsonc`, and headless Edge. The headless Playwright setting (2026-12-22): the configured command opened a page and took a screenshot without a window. P23.1: three runs of 504 tests in 15.6–17.4 s, all passing. P23.2: the new test failed on the old code. P23.3: the new tests failed on the old code. P23.7: the .NET steps of the image in a clone, building and publishing without the NuGet source; the published server started. P23.8: a messy component is fixed in its template, script and `<i18n>` block; `bun audit` finds nothing. P23.9: the browser and emulator checks (see the Status section of `CLAUDE.md`), the full formatting pass, build, type-check, lint, 614 client and 525 server tests, `bun audit`.
- **Checked on GitHub** (2026-12-22, by the user): a manual run of `build_deploy.yml` on `dev` took 2m58s instead of 4m46s (tests 3m → 1m, image 1m30s → 1m45s).
- **Not checked:** running the built image, the pinned action in `android.yml`, the phone, the policy behind SWAG.
- **Open items:** none.
