# Sync

The server stores what the devices send, and the devices do the merging. This page has the requests between them, the device's own database, the engine that runs the sync, and the rules that merge two edits of the same note.

## Sync protocol

### Pull

`GET /api/Sync?since=<cursor>` runs in a deferred transaction, a consistent WAL snapshot. (EF's `BeginTransactionAsync` is `BEGIN IMMEDIATE` on SQLite, a write lock, so reads use `BeginDeferredTransactionAsync` from `Utils/Extensions.cs`.)
- It reads the user's `SyncRevision` (the returned `cursor`) and `PurgedRevision` first.
- `full = since == 0 || since < PurgedRevision || since > SyncRevision` (the last case: the database was restored). A full pull returns every live row; otherwise every row with `Revision > since`, tombstones included, ordered by revision.
- `sendAfterMilliseconds` is the server's setting for how long after its last edit a page sends its changes (`Sync:SendAfterMilliseconds`). It comes with every pull, so open pages take over a new value by themselves.

### Push

`POST /api/Sync` (groups, notes and dashboards, at most 200 changes) runs in one immediate transaction: groups, then notes, then dashboards, saved in between, so a dashboard sees the notes created in the same push. `ISyncService` (scoped) does the work; `SyncController` only checks the batch size and null changes, and the limits are constants on `SyncService`. A checklist's rows are updated in place by `SyncService.SetEntries`, which adds the new ones and removes the rest from `note.Entries` (EF deletes the orphans); load the entries of tracked notes too, because the results are built before `SaveChanges`. Each change carries the entity's full state and the `baseRevision` it was made from. When anything is applied, `SyncRevision` goes up by one for the whole push, and every applied row gets that revision. Per change:

| Situation | Result |
|---|---|
| The id belongs to another user | Rejected, `IdConflict` (that row never leaks) |
| Validation fails | Rejected, `Invalid`, with the reason in `message` (for diagnostics, not display) |
| No such row | Created ("edit beats delete"); a delete of a missing row is Applied with no entity |
| `baseRevision` equals the row's revision | Applied: updated, or made a tombstone |
| Otherwise | Conflict, with the server's entity |

- Applied and Conflict results carry the full server entity; Rejected ones never do.
- **Validation** is the server's own, because MVC's implicit `[Required]` (which also rejects empty strings) is switched off with `[ValidateNever]` on the change DTOs. A malformed body (bad JSON, a missing required property, a null array or a null change) fails the whole push with 400; everything else rejects only its change. The rules: the id isn't `Guid.Empty`; a group name is 1–100 characters, not blank, without control characters, stored as sent; a title is at most 500 characters; a text note has `text` (at most 100 000 characters) and no `items`, a checklist the reverse; the checklist limits hold, entry ids aren't `Guid.Empty` and are unique; a null entry or `children` list rejects that change; sort keys match `^[0-9A-Za-z]{1,256}$`. Deletes are checked for the id only.
- **No-ops:** an update identical to the row, or a delete of a tombstone, is Applied without a new revision when its base matches; with an outdated base it is a Conflict, which the client resolves (echo detection, "deleted on both sides").
- **Tombstones:** an update based on a tombstone's revision brings it back.
- **Deleting a group** moves its live notes out of it (`GroupId` and `Revision` change, `UpdatedAt` doesn't). A note change in the same push based on the revision before the move still applies. A note that names a missing or deleted group is applied without a group, so live notes only reference live groups of the same user.
- **Dashboards** follow the same table and rules as groups; their items are updated in place like checklist entries (`SetItems`). Items naming a note or a group page that isn't the user's (tombstones count as the user's) are dropped, not rejected.
- **History:** what a push applied is recorded in a version (see [History](history.md)). Conflicts, rejects and no-ops record nothing, and neither do dashboards: a layout is like the order of notes.
- `CreatedAt` and `UpdatedAt` are server times. Wherever the server orders notes or groups it sorts in memory, ordinally by key, then by id, with pinned notes first.

### Events

Every open page keeps a connection to `GET /api/Sync/Events`, to hear of changes at once (server-sent events). It gets `{ revision }` when it connects, whenever it is woken, and every 25 seconds, so that proxies don't cut a silent connection and the page notices a dead one. Nothing else is sent: the page pulls when its cursor is another revision, so a lost event does no harm, and every rule of sync stays in the pull and the push.
- `SyncNotifier` (a singleton, in memory) knows the connections. A push wakes those of its user after its commit, when something was applied, which covers the edits of AI apps too. `SessionService.InvalidateCache` wakes all of them, because every logout, erase, password change and deleted user calls it.
- A woken connection reads the revision together with its session (`GetRevision`), and ends when the session is gone, expired or waiting to be erased. The page isn't told why: it finds out with an ordinary sync.
- It also ends when the server stops (`ApplicationStopping`), because an open connection would hold that up. A user can have 50 of them; the next gets 429.
- `X-Accel-Buffering: no` keeps nginx from holding the messages back. The request is left out of the request metrics (`[DisableHttpMetrics]`) and the traces, since it lasts as long as the page is open.

### Widget data

`GET /api/Widget` returns the live groups and notes in their order (pinned notes first), with `ETag: "<SyncRevision>"` and `Cache-Control: no-cache`. A matching `If-None-Match` (or `*`) gives 304. It has its own note projection, because the widget DTOs differ; it shares only `SyncMaps.ToItemData`.

## Local database

Each user has a Dexie database `notes-<userId>` with the stores `notes` (`id, dirty, groupId`), `groups` (`id, dirty`), `dashboards` (`id, dirty`), `meta` (the cursor, the last sync time, the history cursor, and how far back the history download got), `versions` (`id`), `versionNotes` (`id, versionId, noteId`) and `versionGroups` (`id, versionId, groupId`) (the copy of the history; see [History page](history.md#history-page)) and `sliders` (`[noteId+name]`, the slider values set on this device, which never sync; see [Text formatting](text-formatting.md)). Version 6 added `dashboards` and deletes the cursor, so the first sync after the update is a full pull (a 1.12 page could pull, without the protocol header, past dashboards it didn't store). Version 7 gives the stored items `inDrawer: false`, as the server's migration does. Version 8 adds the sharing state to the notes and deletes the cursor again. A note, group or dashboard record holds the synced fields plus its sync bookkeeping:
- `dirty` (0 or 1, because IndexedDB can't index booleans) and `localVersion`, raised by every local edit;
- `serverRevision` and `base`, the last synced fields, which merges start from;
- `sent {localVersion, payload, unconfirmed}`: the pushed payload, and up to 5 earlier ones whose response never arrived;
- `pendingServer`: a server version that can't be merged without a conflict copy, waiting until the editor of that note closes;
- `syncError`: a rejected change, not pushed again until the next local edit.

A note also has its sharing state, `sharedBy` (a received note: from whom, whether it can be edited, whether the sharing has ended) and `sharing` (an own one that others have). It isn't a field: it is never edited, merged or pushed, but replaced by every server version. `isReadOnly` reads it, and `editNote` refuses content changes of such a note, whichever part of the app asks. `updateNote` returns whether something changed, for callers that must know.

Every local edit goes through the helpers in `db/database.ts` (wrapped by `stores/notes`): one read-write transaction that changes only the edited fields, raises `localVersion`, sets `dirty` and clears `syncError`. Never `put()` an object built from older component state, and never store Vue proxies (IndexedDB can't clone them: unwrap with `toRaw`). A record the server never had is deleted at once; other deletes are tombstones until the server confirms them, and confirmed tombstones are dropped. Components read `liveNotes`/`liveGroups`, kept current by Dexie's `liveQuery`.

## Sync engine

`stores/sync` owns the one `SyncEngine` (`sync/engine.ts`) and the `LiveUpdates` beside it. `App.vue` starts them when the session has a user and stops them when the session is cleared; the login page starts them before redirecting.
- **Runs** are single-flight in a tab and hold `navigator.locks` lock `notes-sync-<userId>` across tabs. They start at login or start-up, on the `online` event, on focus and when the page becomes visible, after the last local edit once the server's pause has passed (`sendAfterMilliseconds` of the last pull, 1.5 s by default), when the server announces a change, every 60 s while visible, and from the sync status button, "Sync now" or the Android app's `syncNow`.
- **A run** is up to 5 passes of:
  1. **Push** dirty groups, then dirty notes, then dirty dashboards, in batches of at most 200 changes and about 4 million JSON characters. `sent` is saved before sending. Records with `syncError` or `pendingServer` wait.
  2. **Apply the results** in one transaction (never awaiting the network inside one). The record takes the server entity as `base`. If it wasn't edited since it was sent, it takes the server's fields and is clean; otherwise the current record is merged against the sent payload and stays dirty. A Conflict whose server fields equal a sent payload is an echo of a lost response and counts as Applied. A record gets at most 3 merges a run.
  3. **Pull** since the cursor. A full pull drops clean records the server no longer has. Server versions are merged into a note that is open in the editor too (`hold`). Only one that would make a conflict copy goes to `pendingServer`, so the text isn't taken away from under someone who types it: the note then isn't pushed until the editor closes, or until a newer server version fits.
  4. **Repair key ties** (below), and push the repaired records in the same run.
  5. Save the cursor, and send the widget snapshot when running in the Android app.
- **History** is pulled after the passes, still inside the lock, at most 25 pages a run (`sync/history.ts`, `pullHistory`): first the new versions, then the older ones, from the newest towards the oldest. `historyOldest` in `meta` keeps how far that got, so an interrupted download continues in the next run, and the page already shows what is there. A full page clears the copy first, and every page deletes the versions below `floor`. A failed history pull only logs (a 401 still stops the engine), and the next run tries again.
- **Live updates** (`sync/liveUpdates.ts`, with the browser's `EventSource` in `services/syncEvents.ts`): while the page is visible and online it keeps the connection of `GET /api/Sync/Events`. Hidden tabs, minimised windows and the Android app in the background have none, and catch up when they are shown.
  - `announce(revision)` waits for a running sync, then runs one unless the cursor is at that revision, so a device's own changes cause no second run. A failed run that waits to be retried is retried at once, because the server is there.
  - `EventSource` never says why a connection failed. So `LiveUpdates` closes it at the first failure, or after 60 s without a message, and asks for one ordinary run (`poll`), which finds a lost session, an erase or an unreachable server the usual way. Then it connects again after 2 s, doubled up to 5 minutes. A connection that lasted a minute starts that over, and so does the page coming back into view or online. A run that finds the server again after failed ones connects at once.
  - Nothing depends on the connection: behind a proxy that blocks it, the page still syncs every 60 s.
- **The status icon** (`SyncStatus`) shows `shownStatus` rather than `status`: a run shows only when the user asked for it or when it takes longer than half a second. After edits it goes back to "synced" once a second passes without another one. Otherwise it would change with every pause in typing.
- **Errors:** network errors, 5xx and 429 set the status to offline or error and back off from 2 s to 5 minutes; they never log out. A 401 stops the engine (the interceptor already went to the login page) and keeps the local database. A Rejected change sets `syncError`, unless the record was edited after it was sent.
- **Group deletes:** deleting a group locally clears `groupId` in the notes' fields and their `base` without making them dirty. The deleted record keeps their ids (`removedNoteIds`) until the delete is synced, so the History page can undo it offline. When the server brings a deleted group back (edit beats delete), the next pull is a full one.
- **Notices** come with every pull (`onNotices` → `openNotices` in `stores/sync`), and `NotificationBell` in the top bar shows them. The last ones are also kept in `meta`, for a start without a connection. `utils/notices.ts` has the icon and the buttons of each kind, and the bell their texts. "Log it out" and the buttons of shared notes ask first and say what will happen (`confirmations`); dismissing an invitation is declining it, so it asks too.
- **Logout** runs a last sync, offers "Log out anyway" when changes are still unsynced, then deletes the local database and the session store, and tells the Android app to forget its widget token.

## Merge rules

The merge functions (`sync/merge.ts`, `textMerge.ts`, `tableMerge.ts`, `checklistMerge.ts`) are pure and table-tested.
- **Shortcuts:** if local equals server, keep it; if local equals base, take the server; if the server equals base, keep local. A tombstone base counts as no base.
- **Deleted on both sides:** the delete is done: take the server tombstone and clear `dirty`, without another push. This also covers the Conflict a delete of a tombstone gets with an outdated base.
- **Shared notes** (`NoteAccess`): a delete wins on either side, because the others keep their note. In a read-only note the server's content wins, and the group, key, pin and collapsing merge as usual. Content that was changed here before the note became read-only goes into a conflict copy, which is an own note.
- **Fields** (title, entry text, group, sort key, pin, checked, collapsed; a group's name, key and `hiddenFromHome`): the local value wins if it changed since base, otherwise the server's.
- **Plain text** merges by line with `node-diff3` (false conflicts excluded). Edits of adjacent lines conflict, as in GNU diff3; edits separated by an unchanged line merge.
- **Tick boxes and tables** merge in smaller pieces, but only where the merge by line finds a conflict (`mergeTicksAndTables`), so everything else keeps its result. The merge by line also doesn't count when a table's row means something else in its result than on the side it came from (`keepsRows`): the first row turns the header column on for all, and a `^` belongs to a row above.
  - A tick box is a value of its own: a box ticked on one side stays ticked when the other side changes the text around it or ticks the box on the next line.
  - A table merges row by row and cell by cell. Rows have no ids, so `matchRows` finds them by their texts and then by how much two rows have in common. Rows added on both sides stay, a changed row survives being deleted on the other side, and the order is the server's, with the rows added or moved here after the row they follow here. A row that was added to a merged cell stays below it.
  - It stays a conflict when both sides changed the same cell differently, when one side added, deleted or moved a column and the other changed the table too, or when a merged cell would get other rows or columns than on its side (`keepsMerges`).
  - The texts of checklist entries with a tick box or a table merge the same way; where that fails, the local text wins, as for every entry.
- **Type:** when both sides changed the content and the types differ, it is a conflict.
- **Checklists** are flattened to `id → {parent, order, text, checked, collapsed}` and merged entry by entry. Additions from both sides stay; edit beats delete, and an orphan joins its nearest surviving ancestor (or the root). The order starts from the server's and re-inserts locally moved or added entries after their local previous sibling. A move that would make a cycle falls back to the server's parent, entries deeper than 8 levels move up beside their depth-8 ancestor, and more than 2000 entries is a conflict.
- **Dashboards:** name, key, Columns and Rows merge as fields. Each side's items are first scaled to the merged size (a drawer item keeps its place), then merged by page and note: an item takes the local side if it changed since base, otherwise the server's; additions from both sides stay, and a removal applies unless the other side changed the item. Overlaps are left to the grid, which moves the later card down, so a dashboard never makes a conflict copy.
- **Conflict copy:** when a merge can't be done, the local version becomes a new note (a new id, no base) titled "`<title>` (conflict copy)" or "(ütköző másolat)" in Hungarian, placed right after the original in its section, and the original takes the server's version, in one transaction.

## Order and keys

`sync/keys.ts`:
- Keys are compared ordinally, then by id. `keyBetween(prev, next)` never throws: it skips invalid or equal neighbours.
- A dropped note goes right after its new previous neighbour in the **global** order (`keyForDrop`), so a move on a group page lands between the notes shown around it without tying with a note outside the group. Pinned and other notes are ordered apart (two grids, so a drag stays in its section); pinning keeps the key.
- A new note goes before the first unpinned note; a new group after the last group.
- `repairTies()` runs after every pull: within a run of equal keys it keeps the smallest id and re-keys the rest, so every device computes the same keys. Notes are repaired per section.
