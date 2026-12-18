# P19: Note history

## Context

Notes keeps only the current state of a note: once an edit syncs, the earlier text is gone, and a deleted note can't be brought back. The user wants a **History**: see what changed in the notes (and on which device), undo a change or restore an earlier version, and bring back deleted notes.

Decisions so far (from the user):
- **The server is the ground truth**; each device keeps a copy of the history in IndexedDB, so it works offline, the same way notes do.
- **Bursts merge**: edits from the same session within 10 minutes of its last version update that version; another device or a pause starts a new one.
- **Retention**: the last *N* versions per user, no time limit, no per-note limit. *N* is configurable and not settled yet (default 1000; revisit after trying it).
- **Scope**: restore a version, diff against the previous version, restore deleted notes, show the device.
- **UI**: a History page with a timeline of dots, not a per-note dialog (the user's design, tried as a proof of concept).

**This plan lives in the repo** (the user's request, so later sessions can pick the work up). Keep the [Progress](#progress) section current: each sub-phase updates it (done, in progress, next, its commits, anything left open) in its own commit, and any design decision made on the way goes into the plan too. `CLAUDE.md`'s Status points here while the work is in progress. Once P19.5 has folded everything into the docs, ask the user whether to delete this file (as `docs/plan.md` was) or keep it.

The work runs in sub-phases on `dev`; its decisions go into `ARCHITECTURE.md`, `README.md`, `DEVELOPMENT.md` and `CHANGELOG.md` once the last sub-phase is done. Release: server and web app 1.7.0 (no Android release; the app gets it through the WebView).

## Design

### What a version is
- A snapshot of a note's **content**: title, type, text or the checklist tree (as JSON, `ChecklistItemData[]`, ticks and collapsed state included), plus the group, sort key and pin at that time (needed to restore a deleted note in place).
- **Kinds**: `Created`, `Edited`, `Deleted` (holds the content *before* the delete), `Restored` (an update that brought a tombstone back), `Imported` (the baseline made for notes that existed before history, see below).
- Only content changes make or update a version: title, type, text, entry text, ticks, entry structure and order. Pin, group, sort key and collapsing alone don't (and a group delete moving notes doesn't).
- **Device**: the version keeps the session id (set null when the session goes) and copies of the session's `DeviceName`, `UserAgent` and `Kind`, so the label outlives the session. The client labels it like the Sessions list (`utils/userAgent.ts` `describeUserAgent`, the device name for app sessions).

### Recording (server, in the push)
In `SyncService.PushNote`, after a note change is applied with a content change (or created, deleted, restored):
- if the note's latest version has the same session, is not `Deleted` or `Imported`, and its `UpdatedAt` is within `History:MergeWithinMinutes` (default 10) of `push.Now`, **update it in place** (content, `UpdatedAt`, new `Revision`);
- otherwise **add** a version. A delete or a restore always adds one.
- The version's `Revision` is the push's revision (`push.GetRevision()`), in the user's `SyncRevision` space, so the client can pull versions incrementally like notes.

### Storage
New table `NoteVersions` (`Notes.Persistence/Models/NoteVersionDbo.cs`, `Configurations/NoteVersionConfiguration.cs`, a migration):

| Column | Notes |
|---|---|
| Id (long, autoincrement) | the order of versions |
| UserId, NoteId | NoteId → Notes cascades (a purged tombstone takes its history); UserId → Users cascades |
| Revision | index (UserId, Revision) |
| Kind | enum as int |
| SessionId?, DeviceName?, UserAgent?, SessionKind? | SessionId → Sessions, set null |
| CreatedAt, UpdatedAt | server times; UpdatedAt is the end of the burst |
| Title, Type, Text?, Items? (JSON text), GroupId?, SortKey, Pinned | the snapshot (GroupId not a FK) |

Users gets `HistoryFloor` (long): the lowest version id kept by the last trim.

**Backfill**: a startup step like `GroupKeyBackfill` (`HistoryBackfill`) gives every live note without versions an `Imported` version with its current content (time = `UpdatedAt`, no session), so the first real edit has something to diff against.

### Retention (maintenance)
`MaintenanceService` gets a `TrimHistory` job: per user, keep the newest `History:KeepVersions` (default 1000) by id, **plus each note's latest version** (so every note keeps a baseline and a deleted note stays in the trash until its tombstone is purged). It sets `Users.HistoryFloor` to the id of the oldest version kept by the count. Purged tombstones take their versions by cascade (the existing `PurgeTombstones`).

New options class `HistoryConfig` (`KeepVersions`, `MergeWithinMinutes`, `Validate()`, defaults as constants in `SyncService`/`MaintenanceService`), in `appsettings.json` and the README's configuration table.

### API
`HistoryController : ControllerWithUserBase`, `GET /api/History?since=<cursor>` (session):
- returns `{ versions: NoteVersionData[], cursor, more, floor, purgedRevision, full }`; versions with `Revision > since`, ordered by revision, in pages of about 200 versions / 4 million characters that never split a revision;
- `full` when `since == 0` or `since > SyncRevision` (a restored database): the client replaces its copy;
- read in a deferred transaction (`BeginDeferredTransactionAsync`), like the sync pull.
- No protocol change: it's a new GET, and the sync change DTOs stay the same. `SyncController.Push` passes the session (id) into `ISyncService.Push` for the device fields.
- Regenerate `src/models/api.ts` (`bun run generate:api`).

### Client copy and sync
- Dexie version 4: a `history` store (`id, noteId, revision`), and `historyCursor` in `meta`.
- The sync engine (`sync/engine.ts`) pulls history after the notes pull in each run (`useApi().syncApi`), page by page while `more`. A history failure never fails the notes sync; it is retried on the next run.
- Applying a page: upsert by id; then drop versions with `id < floor` unless they are their note's latest; then drop every version of a note whose latest version is `Deleted` with `revision <= purgedRevision` (its tombstone was purged). These mirror the server's rules, so the copy stays the same as the server's without a full re-fetch.
- `src/test/fakeSyncServer.ts` learns the history rules (recording, merging, trim, paging), kept in step with the server.

### UI (the user's design; a proof of concept was shown in chat on 2026-12-18)
- **History page** (`src/pages/history.vue`, a drawer entry "History", `mdi-history`), reading the local copy with `useLiveQuery`, so it works offline.
  - **Timeline** at the top: a horizontal scroller of dots. A dot is a **burst across notes**: consecutive versions from the same session within `MergeWithinMinutes` of each other form one dot (grouped on the client from the versions' times and sessions). Dots are coloured by device, grouped into day segments with a label each; it starts scrolled to the right with the newest dot ("now") selected. A line under the timeline gives the selected dot's device, time and number of notes (in place of a tooltip per dot, which would mean hundreds of overlays and needs a long press on phones); each dot's `aria-label` has the device and time, and the arrow keys move the selection.
  - **Any point in time can be rebuilt**: a note's state at a point is its latest version with `id <=` that point's version (a `Deleted` version means it didn't exist). `utils/historyState.ts` (pure, tested) does this and the comparison.
  - **Selecting a dot** shows what that dot changed, like a git commit: only the notes it changed, each compared with its state just before the dot, one card each (title, Created/Edited/Deleted, device), added text green and removed text red. No comparison of two dots or "since then" view.
  - **The cards use the notes' own layout**: the same grid as `NotesGrid` with the device's view mode (`appStore`, `NotesViewMode`: Card caps each card's height and scrolls it, Continuous shows them whole in one column).
  - When notes have unsynced edits, the "now" end shows them as a "Not synced yet" point.
  - **Two buttons on an Edited card**, each opening a dialog with a preview (the current note → the result, in the same green/red diff) before anything is written:
    - **Undo this change** (like `git revert`): removes only what this dot did and keeps every later edit. A 3-way merge with base = the note after the dot, local = the note now, server = the note before the dot, using the existing `mergeText` (`sync/textMerge.ts`) and `mergeChecklist` (`sync/checklistMerge.ts`) and the field rule of `sync/merge.ts` for the title. When it can't apply cleanly (later edits touched the same or adjacent lines, a type change, the checklist limits), the dialog says so and offers "Restore this version" instead.
    - **Restore this version**: the note's whole state right after the dot. The preview shows what the later edits lose.
    - Either way the result (title, type, content) is written as one local edit through the `db/database.ts` helpers, as the editor does, so it syncs, merges and becomes a new version itself, which can be undone in turn. Pin, group and order stay as they are.
  - A **Created** card has only "Restore this version" (undoing a creation would be a delete; the notes view does that). A **Deleted** card has "Restore note" (below), shown only while the note isn't live. This replaces a separate trash page.
  - `utils/historyRestore.ts` (pure, tested) computes both results, so the dialog's preview and the write use the same code.
- The History page is the only way in (no button in the note editor).
- The burst window is sent to the client in the history response (`mergeWithinMinutes`), so the dots match the server's merging.
- Phones: the timeline stays a horizontal scroller with larger hit targets.
- **Diffs** (`utils/noteDiff.ts`, pure and table-tested):
  - text: by line with `node-diff3`'s `diffComm`, shown as added/removed lines (raw text, tags as typed, never `v-html`);
  - checklist: entries matched by id (reuse the flattening in `sync/checklistMerge.ts`), each marked added, removed, text changed (with its line diff), ticked/unticked, or moved; unchanged entries shown dimmed, collapsible runs of them;
  - title and type changes as a header line.
- **Restoring a deleted note** (from its Deleted card on the History page) creates the local record with the note's own id, the last content, its sort key and pin, its group if that group is still live, and `serverRevision` = the delete's revision; the push is "an update based on a tombstone's revision", which the server already accepts and records as `Restored`. A purged note on the server is simply recreated; a note already restored elsewhere conflicts and merges as usual.
- Texts in English and Hungarian (component `<i18n>` blocks); the page title in `plugins/i18n.ts`.
- Settings → Sync card: the number of cached versions next to the storage use (small, optional).

## Sub-phases

0. **P19.0 Plan in the repo**: `docs/history-plan.md` with the Progress section, the CLAUDE.md Status line; commit and push `dev`.
1. **P19.1 Server**: `NoteVersionDbo` + configuration + migration, `HistoryConfig`, recording and merging in `SyncService`, `HistoryBackfill`, `TrimHistory`, `HistoryController`, tests.
2. **P19.2 Client copy**: Dexie version 4, engine history pull and the trim/purge rules, `fakeSyncServer` history, generated API types, tests.
3. **P19.3 History page**: `historyState.ts` and `noteDiff.ts`, the timeline, the change cards.
4. **P19.4 Restore**: `historyRestore.ts`, Undo this change and Restore this version with their previews, and bringing back deleted notes.
5. **P19.5 Docs and release prep**: fold decisions into `ARCHITECTURE.md` (data model, sync protocol, maintenance, web client sections), README (feature, configuration), CHANGELOG `## Unreleased`, CLAUDE.md Status; formatting pass.

## Critical files
- `Notes.API/Services/SyncService.cs`, `Interfaces/ISyncService.cs`, `Controllers/SyncController.cs`, new `Controllers/HistoryController.cs`, `Services/MaintenanceService.cs`, new `Models/Configs/HistoryConfig.cs`, `Program.cs` (options, backfill), `Models/Responses/History/*`.
- `Notes.Persistence/Models/NoteVersionDbo.cs`, `UserDbo.cs`, `NotesDbContext.cs`, `Configurations/`, `Migrations/`.
- `Notes.Client/src/db/database.ts`, `sync/engine.ts`, `test/fakeSyncServer.ts`, `models/api.ts`, new `pages/history.vue` with its timeline and card components, new `utils/historyState.ts` and `utils/noteDiff.ts`, the drawer in `App.vue`/layout.

## Verification
- **Server tests** (`Notes.API.Tests`, new `HistoryTests`, `TestClock` for the window): a create, edits within and after the window, edits from two sessions, placement-only changes (no version), delete and restore kinds, conflicts and rejects record nothing, another user's history is never returned, paging never splits a revision, `full` after a restore, the backfill, trimming (count, each note's latest kept, floor), purge cascade. `dotnet test Notes.API.Tests/Notes.API.Tests.csproj`.
- **Client tests** (vitest): `noteDiff` tables; engine history pull against `fakeSyncServer` (incremental, paged, floor and purge drops, history failure doesn't fail the sync); `historyState` (state at a point, burst grouping) and `historyRestore` tables (undo with later edits elsewhere in the note, undo that conflicts with a later edit, undo of ticks, renames and checklist moves, restore this version); restore written as an edit. `bun run test`, `bun run type-check`, `bun run lint`.
- **Browser** (built-in browser, dev stack, `admin`/`admin`): edit "P18 recipe" in bursts from two profiles and check the list and device labels; diffs for a text note and "Widget wrap test" in both view modes; undo an older change after later edits (a clean one and a conflicting one), restore a version, check both sync to the other profile; go offline and open History (cached); delete a note, restore it from its Deleted card, check the other profile gets it back; check that the dots merge bursts across notes; try the default N (1000) against the dev data and decide whether to change it. At 800 px and 375×812.
- **Formatting pass** at the end (`DEVELOPMENT.md`, "Formatting"), then build, type-check and test again.

## Progress

| Sub-phase | State | Commits | Notes |
|---|---|---|---|
| P19.0 Plan in the repo | done | 4f3169a | |
| P19.1 Server | done | b9a4609 | `NoteVersions` table and migration `NoteHistory`, recording in `SyncService.Record`, `HistoryService`/`HistoryController` (`GET /api/History`), `HistoryBackfill`, `MaintenanceService.TrimHistory`, `HistoryConfig` (`History:KeepVersions`, `History:MergeWithinMinutes`), `HistoryTests`. The formatting pass runs at the end of P19.5. |
| P19.2 Client copy | done | 8e090fb | Dexie version 4 (`history` store, `historyCursor` and `historyMergeWithinMinutes` in `meta`), `sync/history.ts` (`applyHistoryPage`, `versionsToDrop`; the trim and purge drops run only on the last page, when the copy is up to date), `SyncEngine.pullHistory` after the passes inside the lock (failures other than 401 only log), `syncApi.history`, the fake server's history, `history.test.ts`. |
| P19.3 History page | done | acbbd0a | `utils/noteDiff.ts` (word, line and checklist diffs, `foldUnchanged`; words, spaces and punctuation are compared apart), `utils/historyState.ts` (`groupPoints`, `pointChanges`, `unsyncedChanges`), `HistoryTimeline` (day segments, device colours from a fixed list in order of first appearance, the baseline grey, the unsynced dot hollow), `HistoryChangeCard` and `HistoryDiff` (raw text, no `v-html`; long unchanged runs fold, a click opens them), `pages/history.vue`, the drawer item. Points are ordered by their first version's id, so a burst that the server kept merging (same session, same note) stays where it started even when another device's dot came in between. Checked in the built-in browser at desktop width and 375×812, both view modes, with a second session from PowerShell. |
| P19.4 Restore | done | "Added undo and restore to the History page" | `utils/historyRestore.ts` (`undoChange`: `mergeNote` with base = after, local = now, server = before; it also refuses when a later edit changed the title the change renamed, or an entry the change added, removed, edited or ticked, because the checklist merge would keep the later edit silently), `HistoryRestoreDialog` (the preview is the note now against the result; a conflict offers "Restore this version"), `restoreNote` in `db/database.ts` and the notes store (a tombstone base at the delete's revision, or an unconfirmed local delete undone in place). Buttons: an Edited card of a live note has both, Created, Restored and Imported cards "Restore this version", a Deleted card "Restore note" while the note isn't live, and any card of a note that isn't live brings it back with that version; the unsynced dot has none. A delete and a restore in one dot show as Restored. Checked in the built-in browser: a clean undo of an older checklist change after a later edit from another session, a conflicting undo of a text line edited later, the switch to restore, and a delete restored from its card (the server recorded `Restored`, the second session got the note back). |
| P19.5 Docs and release prep | done | "Documented the note history" | Folded into `ARCHITECTURE.md` (startup, data model, API, sync protocol, maintenance, local database, sync engine, a "History page" section), `README.md` (feature, the History page, the two settings), `CHANGELOG.md` (Unreleased), `CLAUDE.md` Status. Formatting pass, then 291 server and 529 client tests, build and lint green. The dev data had 33 versions of about 350 characters each. |

**Open:** the default of `History:KeepVersions` (1000) is to be tried on the dev data and settled with the user.
