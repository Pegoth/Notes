# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Notes is a self-hosted, multi-user notes service: plain-text and nested-checklist notes in a local-first Vue PWA, served by a .NET 11 API on SQLite, plus an Android app (a WebView shell around the PWA) with home-screen widgets. All planned work is done; changes now come as separate requests.

## Docs

The documentation is in `docs/`, one page per topic. Only the conventions are loaded with this file (at the end of this section). **Read the pages of an area before working on it**, and all of them when a task touches several areas:

| Task | Pages in `docs/` |
|---|---|
| Running, building, commands, the repo's layout, an error from the tools | `development/setup.md` |
| Tests | `development/tests.md` |
| How the parts fit together | `architecture/overview.md` |
| The API, the database, migrations, maintenance | `architecture/server.md`, `internal/server.md` |
| Login, sessions, login notices, two-factor authentication, passkeys | `architecture/authentication.md` |
| Sync, live updates, merging, the local database, the order of notes | `architecture/sync.md` |
| Sharing, links to notes | `architecture/sharing.md` |
| History | `architecture/history.md` |
| AI apps (MCP, OAuth) | `architecture/ai-apps.md` |
| The web app | `architecture/web-client.md`, `internal/client.md` |
| Text formats, links, sliders, calculations | `architecture/text-formatting.md`; the syntax: `guide/text-formatting.md` |
| The Android app, the emulator | `architecture/android-app.md`, `development/android.md`, `internal/android.md` |
| Checking something in a browser | `internal/browser-checks.md` |
| A release | `development/releases.md`, `internal/release-checks.md` |
| The docs, their images, the site | `development/documentation.md` |

`guide/` is for users and server owners: the features, running the server, its settings, and how to use everything. `internal/` holds working notes, which are in the repo but not on the published site.

Keep them current: a change to behaviour, configuration, commands or design updates the page that describes it in the same commit, and a change users would notice adds its line under `## Unreleased` in `docs/changelog.md` (`docs/development/releases.md`, "Versions").
- **New features are documented:** a new feature adds its section to `docs/guide/features.md` (and to the guide's page on its topic), with a new image in `docs/public/images/`. `README.md` and the site's start page (`docs/index.md`) name only the main features.
- **Images stay current:** a change to how a feature looks retakes the images that show it, under the same names. Check `docs/guide/`, `docs/index.md` and `README.md` for every image of that feature.
- **Keep this file short:** every session loads it. What a task teaches that the docs don't say goes into the page of its area in `docs/internal/`.

@docs/development/conventions.md

## Workflow (requested by the user)

- Run the formatting pass ("Formatting" in the conventions) at the end of every task, not after individual changes, then build, type-check and test again. Step 1 covers only the C# files changed since the task began; the full pass runs before a release. The full versions of steps 1 and 2 are the user's VS Code task "ReSharper: Full Cleanup" (`%APPDATA%\Code\User\tasks.json`), which the user's other projects share; re-read it if it changed.
- **Plans** of features that are being worked on are copied to `plans/<feature>-plan.md` in the repo's root, never to `docs/`. The plan has a Progress section, kept current after each part (done, next, commits, open items), and Status below points to it, so that a later session can continue. Once the feature is done, its decisions go into the docs; ask the user before deleting the plan.
- Where to commit (in the `git-commit` skill's format):
  - A new feature goes on `dev`. If `dev` doesn't exist, create it from `master` first; push `dev`.
  - A change that needs no release (docs, CI, tooling) can go on `master` directly.
- Merge `dev` into `master` and push release tags (`v*`, `android-v*`) only when the user asks for a release. Once a feature is done on `dev`, the user usually says "merge dev to master and create a new release": that is the go-ahead for all of "Making a release" in `docs/development/releases.md`.
  - Work out what to release from the changes since the last tags: `Notes.API`, `Notes.Persistence` or `Notes.Client` → server and web app (`v*`); `Notes.Droid` → the app (`android-v*`). Tests, docs and CI alone need no release.
  - A new feature raises the minor version, fixes and small tweaks the patch version (as 1.1.1 and 1.4.1 did). Ask only when it isn't clear, for example for a breaking change.
  - Only a tag builds a release; pushing `master` only publishes the docs, when they changed. Updating the Unraid container stays with the user.
- `DATABASE_KEY` goes only in the Unraid container template: never in `appsettings*.json`, the Dockerfile or the repo, and never in a log.
- Keep the production server's address out of the repo (code, docs, commit messages): the repo and the docs site are public.

## Status

- **Released:** server and web app 1.25.1 (`v1.25.1` on `7117c72`, 2026-12-29): a header column (`||`) and merged cells (`<`, `^`) in tables, and the Table button switches all tables of a note. Android app 1.11.2 (`android-v1.11.2` on `218c3e3`, 2026-12-30): tables with borders in the widgets. The user wanted both as patch versions, although they have new features. Still to be tried by the user: the table grid with the keyboard of their own phone.
- **Production:** Unraid at the user's own domain, behind SWAG (`ForwardedHeaders` trusts the Docker network they share), with `DATABASE_KEY` since 2026-12-11. The user updates it right after the build of each release, so it runs the newest one: its version isn't tracked here, and needs no reminder (as the user wants). `Sync__SendAfterMilliseconds` is at 500 there (the default stays 1500, as the user wants). Turning on AI apps there is up to the user (`Mcp__Enabled` and `Mcp__PublicUrl` in its template). Since 1.19.0 the server backs the database up itself before a migration (`/data/backup`, the newest 2), so an update needs no backup by hand any more.
- **In progress:** nothing.
- **The docs site** is published since 2026-12-23: https://pegoth.github.io/Notes/.
- **Checks:** `docs/internal/release-checks.md` says what was checked for each release and what wasn't, what is known to work in real environments, and what the phases (P1–P28) in commit messages were.
- **Open questions:** the default of `History:KeepVersions` (1000), to be settled with the user once real history builds up; it is configurable per server (`History__KeepVersions`). Since 1.11.0 it counts whole versions (dots), so 1000 reach further back than before. Since notes can be shared, two people who edit the same note in turns make a version with every turn, which uses the kept versions up faster; if that matters, consider a limit per note or merging one's own versions across another author's.

## Decisions and gotchas

- Settled with the user (P23), so don't propose them again: `DEFAULT_PASS` stays as it is, `LogWrapper` stays on GitHub Packages (Gitea builds with a copy of its own), the Dockerfile keeps its separate build and publish stages, the type-check keeps `--force`, and there is no lint cache.
- Settled with the user (P28): everyone who shares a note has a history of their own; a user name that doesn't exist always looks like "waiting"; a received note is tinted as a whole ("I want it to be very obvious"); invitations and links end only when the user set an end, never by a server default; notices show only in the bell, without a banner. Left out on purpose: notifications of the phone or PC while Notes is closed, sharing whole groups, and a mark for shared notes in the widgets.
- `gh` works on this machine, read-only; the remote is `https://github.com/Pegoth/Notes.git`. `git push origin` pushes to the user's Gitea as well, which builds everything a second time with `.gitea/workflows`: change a workflow in both folders ("GitHub and Gitea" in `docs/development/releases.md`).
- `git merge` can't read its message from stdin (`-F -` works only for `git commit`): use a file. Check that `master` is at the merge commit before tagging it: `v1.14.1` was first pushed on the old `master` by mistake; its run was cancelled and the tag moved.
- The file tools can write a `\u00A0` escape as a literal no-break space. Check new files with `grep -lP '\xC2\xA0'`.
