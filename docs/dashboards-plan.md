# P22: Dashboards (server and web app 1.13.0)

## Context

The card view puts every card at the same size, in the notes' order. The user wants a third view, **Dashboard**, where cards can be moved anywhere and resized, as in a Jira dashboard. Layouts are stored on the server and sync, so they survive a lost device. There can be several named dashboards. Each device picks the one it shows.

Decisions so far:
- **A dashboard holds a layout per page:** the home page and each group page get their own placement. Pages show the same notes as now.
- **One layout per dashboard, with its own grid size:** each dashboard sets its **Columns** and **Rows** (both 1–12; new dashboards start at 4 × 3). Together they fill the visible notes area: a cell is (width ÷ Columns) × (visible height ÷ Rows), so 4 × 3 shows 12 one-cell notes per screen. A new note takes one cell, a note can span several cells, and the page scrolls when the layout goes below the screen. For a very different screen, make another dashboard. Below 600 px the view falls back to the card view.
- **Picking and managing:** Settings → This device shows, while the view is Dashboard, a dropdown of the dashboards and a link to **Settings → Dashboards** (`/settings/dashboards`, the section right after Groups). That card works like Groups (New, rename, delete, drag to reorder), without the eye button.
- **No pinned section** in this view: pins still count in the other views, in the widgets, and for where new notes are placed.

As with P19–P21, this plan goes into the repo as `docs/dashboards-plan.md` with a Progress section (done, next, commits, open items) and a pointer in CLAUDE.md's Status. Its decisions go into ARCHITECTURE.md and the other docs at release, and then the file is deleted. Work is committed to `dev`.

## Design

**Data model (server)**
- `Dashboards`: Id (Guid, made by the client), UserId, Name (1–100, the same rules as a group name), SortKey, Columns and Rows (1–12), Revision, CreatedAt, UpdatedAt, DeletedAt?. It indexes and cascades like `Groups`.
- `DashboardItems`: one row per placed note on a page. Key (DashboardId, Page, NoteId); Page is a group id, or `Guid.Empty` for the home page. X, Y, Width, Height in grid cells. They cascade with the dashboard. Page and NoteId have no foreign keys, as `ConnectionGroups.GroupId` doesn't, so a layout survives a note or group being deleted and restored.
- Limits: at most 10 000 items a dashboard; 0 ≤ X, 1 ≤ Width, X + Width ≤ Columns; 0 ≤ Y ≤ 100 000; Height 1–100. Each page and note pair appears once.
- A dashboard tombstone clears its name and items, as a group tombstone does.

**Sync.** Dashboards become a third synced kind, after groups and notes:
- `SyncPushRequest.Dashboards` (`DashboardChangeData`: id, baseRevision, deleted, name, sortKey, columns, rows, items) and `SyncPullResponse.Dashboards` (`DashboardData`).
- The same results as groups (Applied, Conflict, Rejected), with the same revision rules.
- The push applies dashboards last, so a note created in the same push already exists. Items naming a note that isn't the user's are dropped, not rejected. The items are updated in place, like checklist entries (`SetEntries`).
- No-op and echo detection as for groups.
- `push` is a new required field, so `ClientProtocol` and `PROTOCOL_VERSION` go from 3 to 4. Old pages get a 426 and update themselves.
- **No history:** a layout is like the order of notes, and History doesn't record dashboards at all. The AI tools and the widgets don't see dashboards, and the Android app doesn't change (no app release).
- Maintenance: `PurgeTombstones` also purges old dashboard tombstones, and deletes items whose note or group was purged.

**Client data and merge**
- Dexie gets a new version with a `dashboards` store (`id, dirty`). `DashboardRecord` = `DashboardFields` + `SyncState`.
- `db/database.ts` gets `addDashboard`, `editDashboard` and `removeDashboard`, which follow `addGroup`, `editGroup` and `removeGroup`. `countUnsynced` counts dashboards too.
- `sync/engine.ts` adds a third `Kind`, next to `this.groups`. Each step that does groups and notes also does dashboards: batching, results, pull, the full pull dropping records, and `repairTies` for the dashboards' keys.
- `sync/merge.ts`: `dashboardsEqual` and `mergeDashboard`:
  - Name, key, Columns and Rows merge field by field. If the merged Columns differ from a side's Columns, that side's items are scaled to them first (as below).
  - Items are keyed by page and note. Each item (X, Y, W, H together) takes the local side if it changed since base, otherwise the server's.
  - Additions from both sides stay. A removal applies unless the other side changed the item.
  - Overlaps left by a merge are resolved when the layout is shown (the grid moves the later card down), so a dashboard never needs a conflict copy.
- `test/fakeSyncServer.ts` gets the same rules.
- `stores/notes`: `liveDashboards` (sorted by key), and wrappers for the helpers above.
- `stores/app`: `notesView` gets `"dashboard"`, and `dashboardId` (per device, persisted). A missing or deleted id falls back to the first dashboard. Choosing the Dashboard view while there are none creates one called "Dashboard" ("Irányítópult").

**Dashboard view**
- **Grid library:** first a short trial of `grid-layout-plus` 1.1 (Vue 3, `v-model` of a layout array, interact.js for touch). If it doesn't fit (touch, Vite 8, keyboard, how it handles our clicks), `gridstack` 14 (no dependencies, maintained). Read their docs before choosing; if neither fits well, ask the user.
- `DashboardGrid` (new) replaces the two `NotesGrid`s in `NotesView` when the view is Dashboard, the screen is 600 px or wider, and there is no filter. While filtering, and on phones, the card view shows.
- **The grid** has the dashboard's Columns across the width. Its row height is the height of the visible scroll area (`useElementSize` on `notes-view__scroll`, minus the gaps) ÷ Rows, so Columns × Rows cells fill one screen, and it follows window resizes. `NoteCard` fills its cells (`full` stays false, so the content scrolls). A card has a minimum height so it stays usable at 12 rows on a short window.
- **Placement** (`utils/dashboardLayout.ts`, pure and table-tested): notes of the page without an item go into the first free cell, scanning row by row from the top. They are placed in the usual order (pinned first, then by key) at one cell each. This placement isn't saved: every device computes the same one.
- **Changing Columns or Rows** scales the stored items in proportion (`scaleLayout`, in the same file: X and Width by the new Columns ÷ old, Y and Height by the new Rows ÷ old, rounded, at least one cell, kept inside the columns). Overlaps from rounding are compacted. It's one `editDashboard` with the new size and the scaled items, so it syncs as one change.
- **Saving:** at the end of a drag or a resize, `editDashboard` stores that page's whole current layout. Notes placed automatically are stored with it; items of notes no longer on the page are dropped. Nothing is written during a drag. Changes that arrive during a drag wait for the drop, as in `NotesGrid`. Dashboards never change `sortKey`.
- **Moving and resizing:** move by the existing `note-card__handle`, with the same 200 ms hold on touch; resize from the bottom-right corner. Clicks, ticking, sliders and text selection on cards work as now. Pull to sync is off during a drag or resize.
- The History page keeps the card grid in the Dashboard view.

**Settings**
- `utils/settingsSections.ts`: `{ id: "dashboards", icon: "mdi-view-dashboard-outline" }` right after `groups`, listed always.
- `SettingsDashboards.vue` (new) is modeled on `SettingsGroups.vue`:
  - the list (subtitle "4 × 3"), drag to reorder (`keyForDrop`/`keyBetween` from `sync/keys.ts`), edit, delete through `ConfirmDialog`, and New;
  - `DashboardDialog` (new) handles New and Edit: the name, plus Columns and Rows as `v-number-input`s (1–12).
- `SettingsDevice.vue`: the view select gets Dashboard (`mdi-view-dashboard-outline`). While it is chosen, a dashboard `v-select` and a "Manage dashboards" link to `/settings/dashboards` show under it. The card size fields stay for Card view only.
- Every text in English and Hungarian.

## Sub-phases

1. **P22.1 Server:** the models, configurations and a migration (`Dashboards`, `DashboardItems`, with the class renamed as `DEVELOPMENT.md` says), the DTOs, `SyncService` push and pull, the limits, `PurgeTombstones`, protocol 4. Tests in `Notes.API.Tests` (`SyncTests` style): create, update, conflict, a delete and an update of a tombstone, items of another user's or a missing note dropped, the limits, the full pull, purge, a protocol-3 client getting 426.
2. **P22.2 Client data and sync:** `bun run generate:api`, `PROTOCOL_VERSION` 4, the Dexie version, the database helpers, the engine's third kind, `mergeDashboard` with table tests, `fakeSyncServer`, engine tests (offline layout edits merging, a dashboard deleted on both sides, a full pull).
3. **P22.3 Settings:** the Dashboards section and card, the device dropdown and link, the view option, creating a dashboard when there is none.
4. **P22.4 Dashboard view:** the library trial and choice, `DashboardGrid`, `dashboardLayout.ts` with tests, saving, the phone and filter fallbacks.
5. **P22.5 Docs and checks:**
   - README: the feature bullet with `images/dashboard.png` and `images/settings-dashboards.png`, with `images/demo-data.js` extended.
   - ARCHITECTURE: data model, sync, the client, Settings.
   - DEVELOPMENT if commands change; CHANGELOG `## Unreleased`; CLAUDE.md Status.
   - The formatting pass, then build, type-check and tests.

## Critical files

- Server: `Notes.Persistence/Models/` (new `DashboardDbo.cs`, `DashboardItemDbo.cs`), `Configurations/`, `NotesDbContext.cs`, `Migrations/`; `Notes.API/Services/SyncService.cs`, `Utils/SyncMaps.cs`, `Models/Requests/Sync/`, `Models/Responses/Sync/`, the `ClientProtocol` constants, `Services/MaintenanceService.cs`.
- Client: `src/sync/engine.ts`, `src/sync/merge.ts`, `src/db/database.ts`, `src/test/fakeSyncServer.ts`, `src/stores/notes.ts`, `src/stores/app.ts`, `src/services/api.ts`, `src/components/NotesView.vue`, new `DashboardGrid.vue` and `SettingsDashboards.vue`, `SettingsDevice.vue`, `src/utils/settingsSections.ts`, new `src/utils/dashboardLayout.ts`.

## Verification

- `dotnet test Notes.API.Tests/Notes.API.Tests.csproj`; in `Notes.Client`, `bun run test`, `bun run type-check`, `bun run lint`, then the formatting pass and all of them again.
- The dev stack (API + `bun dev`) in Playwright at 1280×860:
  - Create two dashboards with different Columns × Rows, and arrange the home page and a group page differently in each. Switch between them. Change a dashboard's size and check that the layout scales. Resize the window and check that the cells still fill one screen.
  - Open a second isolated session and see the same layouts after a sync.
  - Edit offline on both sides, reconnect, and check the merge.
  - Delete a dashboard on one side and see the other fall back.
  - Create a note from PowerShell (the "second device") and see it placed in a free spot.
- 375×812: the view falls back to the card view; the Settings section and the dropdown in both languages.
- An old page (protocol 3) open during the update gets 426 and reloads itself.
- Not covered: the phone, the Android app (no native change), production SWAG.

## Progress

- **Done:** the plan, P22.1 to P22.5 (2026-12-20). Everything is on `dev`, not released.
- **Next:** the release (1.13.0), when the user asks for it: fold these decisions into the docs (ARCHITECTURE.md already describes dashboards) and delete this file.
- **Commits:** e5533f5 (plan), fe12d3b (P22.1), 55ee2c2 (P22.2), 151b48e (P22.3), 7c453fc (P22.4).
- **Decisions made on the way:**
  - The Dexie upgrade to version 6 deletes the cursor, so the first sync is a full pull: a page of 1.12 pulls without the protocol header, so its cursor can be past dashboards it never stored.
  - The grid is grid-layout-plus 1.1.1. Its compaction is off (changed after P22.4, at the user's request), so cards keep the gaps left around them; it ships its styles only as SCSS, so `DashboardGrid` has the few rules it needs. A touch move waits for a 200 ms hold (interact.js `hold`).
  - Dashboards are pushed after notes, and items of notes or group pages the user doesn't have are dropped, not rejected.
- **Checked** in the built-in browser at 1280×860 (Settings, creating a dashboard, the picker, moving and resizing, saving to the server, a group page, a new note in a free cell, two dashboards and a size change, the filter and 375 px falling back to cards) and in a Playwright touch context at 1024×768 (a swipe doesn't move a card, a hold does; the move reached the other session).
- **Not checked:** offline edits merged in the browser (only the engine tests), a 1.12 page updating itself, the Hungarian texts in the page, the phone and the Android app.
- **Open items:** none.
