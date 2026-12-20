# P21: History that works like git commits

The approved plan (2026-12-20). It is deleted at the release, when its decisions are in the docs.

## Progress

| Step | State | Commits |
|---|---|---|
| P21.1 Server | done | "Reworked the history into versions of changes" |
| P21.2 AI apps | done | "Added group history for AI apps" |
| P21.3 Client data | done | "Reworked the History page for the new versions" |
| P21.4 History page | done, checked in the browser | "Reworked the History page for the new versions" |
| P21.5 Docs | done | "Documented the new history" |

Everything is done; the release waits for the user's word, and deletes this file.

**Decided while building:**
- A push writes at most one version, so a page never splits a revision. Besides deletes and restores of something the version already holds, deleting a group with notes the version changed starts a new one too: those notes' changes must say that they were in the group.
- The conversion doesn't show moves and pins made between two old versions, because nobody knows when they happened.

- AI apps: restoring a deleted note puts it back where it was deleted without the permission to organize, as before. With that permission, or with `parts`, the version's pin and group apply.

- Web client: a deleted group remembers which notes it had (`removedNoteIds`) until the delete syncs, so it can be brought back with them while offline. What was deleted can be restored from the "Not synced yet" dot too.
- A restored note's card shows it plainly, without marks, because a restore has no "before".

- The compressed download uses Zstandard where the browser supports it (ASP.NET Core's own preference), otherwise Brotli or gzip. All three came to about a fifth of the size on the demo data.

**Checked:**
- 10,000 generated versions (25 MB of text): downloaded in 8 s (12.5 MB, random text), the page open in 0.9 s, a dot selected in about 50 ms.
- A download cut after 3 pages continued without gaps, with a change made in between.
- A 1.10.0 page with an unsynced note updated itself within seconds of the new server's start; the note synced, and the 11 old dots became 13 (a delete and a restore right after another change have their own now).
- MCP Inspector `--strict`: no warnings; a full, a read-only and a one-group connection saw what they should.

**Open items:** none here. The phone, the Android app and the production server can't be checked from here.

## Context

History (1.7.0, changed in 1.10.0) doesn't match what the user wants: "kinda like git, except versions are created by grouping close modifications together".

| Wanted | Today |
|---|---|
| A version is a group of changes, across notes and groups | The server stores snapshots of single notes; the browser groups them into dots |
| Group changes and moves between groups are recorded | Groups have no history; moves and pins make no version |
| Cleanup: keep the newest n versions, nothing else; `-1` turns it off | Counts note snapshots, can cut a dot in half, keeps one extra snapshot per note; 0 or less stops the server from starting |

It also fixes a bug: dots are tied to the login session, so after a logout a fresh download shows one dot per note.

**Outcome:** one dot = one version on the server, holding the before and after of every note and group it changed. The History page keeps its look and still works offline.

## What the user decided

- Before and after are stored with each change. Stored data is not compressed; the history download is.
- Pinning counts as a change. Reordering notes or groups and collapsing entries don't.
- Restoring a deleted group also puts its notes back, except those moved to another group since.
- "Restore this version" has **four checkboxes: title, body, pin and group**, all ticked by default. The body is restored as a whole; there is no choice per line or entry.
- AI apps get the history of **groups too**.
- No age limit and no size limits. A database of a few GB is fine, but space shouldn't be wasted.

## Behaviour to know

- **Deleting something you just edited starts a new dot**, even within the 10 minutes. Otherwise a note written and deleted within one dot would leave nothing to restore.
- **Only the newest dot can grow.** When two devices (or you and an AI app) edit in turns, their dots alternate, like commits.
- **An edit that is taken back within its dot disappears**, and a dot with nothing left is hidden and doesn't count towards n.
- **The grey "Before history" dot goes away.** Nothing is lost: a note's first change now carries what was there before it.
- **The conversion of the existing history can't be undone.** It runs in one transaction at the first start. Copy `notes.db` before updating the container.
- **Open pages of the old web app update themselves** at their next sync (protocol 3, the existing 426 path).

## Server

### Data model (`Notes.Persistence`)

Replaces `NoteVersions`:

| Table | Columns |
|---|---|
| `Versions` | Id (autoincrement), UserId, Revision, SessionId? (set null), SessionKind?, DeviceName?, UserAgent?, CreatedAt, UpdatedAt, NoteCount, GroupCount (visible changes; both 0 = hidden) |
| `VersionNotes` | Id, VersionId (cascade), NoteId (cascade), Revision, Kind, `Before?`, `After?` (type, title, text, items as JSON, group id, sort key, pinned) |
| `VersionGroups` | Id, VersionId (cascade), GroupId (cascade), Revision, Kind, `Before?`, `After?` (name, hidden, sort key) |

- `Before`/`After` are one optional EF complex type each, stored as columns, so lists can read titles and group ids without the content.
- Kind: Created (no before), Edited, Deleted (no after), Restored (no before), Unchanged (an edit taken back; clients skip it).
- One row per note or group in a version.
- **Content that didn't change is stored once:** a move or a pin leaves the body out of `After`, in the database and in the download. Otherwise deleting a group with many notes would store each of them twice for nothing. `HistoryMaps` and one helper on the client fill it in.
- **Expected size:** 10,000 changes take about 5 MB with notes like the dev data's, and about 200 MB if every one is an edit of a 10,000-character note.

### Recording (`Services/SyncService.cs`)

- `Record` finds the user's newest version. It is continued when it has the same session, is at most `MergeWithinMinutes` old, and the change isn't a delete or restore of something it already holds; otherwise a new version starts. Merging keeps `Before` and replaces `After`.
- Notes are recorded when content, group or pin changed; groups when name or hidden changed.
- A group delete records the group and each note that left it, in the same version (`PushGroups` must load the orphans' entries).

### Cleanup (`Services/MaintenanceService.cs`, `HistoryConfig`)

- `TrimHistory`: find the n-th newest visible version, delete every version below it, raise `HistoryFloor`. No exceptions.
- `History:KeepVersions`: `-1` keeps everything, 1 or more is the count (default 1000), anything else stops startup with a clear message.
- `PurgeTombstones`: deleted groups, like notes, keep their tombstone while a version still mentions them, so they can be restored.

### Conversion (`Utils/HistoryConversion.cs`, replaces `HistoryBackfill`)

- The migration adds the new tables and leaves `NoteVersions`. The conversion reads it with raw SQL, writes the new rows, resets `HistoryFloor` and drops the table, all in one transaction.
- It groups by the timeline's current rule. Rows whose session is gone are matched by device name and user agent, which also repairs dots that fell apart.
- "Imported" rows and rows below the old floor only serve as the `Before` of the next change. An edit with nothing before it is used the same way.

### Download (`HistoryService`, `HistoryController`)

- `GET /api/History?since=<cursor>`: versions written since then, with only the note and group rows that changed, so a growing dot isn't downloaded again on every pause in typing.
- `since=0` returns the **newest** page; `?before=<version id>` continues towards the oldest. A version is never split between pages.
- The response has light `versions` and separate `notes` and `groups` rows; `mergeWithinMinutes` goes away, because the server does the grouping.
- Response compression (Brotli, gzip) for `/api/History` only. The session cookie is `SameSite=Strict`, so no other site can trigger and measure these responses.
- `ClientProtocol` and `PROTOCOL_VERSION` become 3.

### AI apps (`Mcp/HistoryTools.cs`, `ConnectorHistoryService.cs`)

| Tool | Change |
|---|---|
| `list_versions`, `get_version` | Same shape, now with moves and pins; `get_version` can also return the note as it was before the change |
| `restore_version` | New `parts` (title, body, pin, group; default all). Group and pin also need the "organize" permission; what is left out is named in the answer |
| `list_group_versions` (new) | Needs "see history" |
| `restore_group_version` (new) | Needs "restore", plus "delete groups" for a deleted group or "manage groups" for a live one. Puts the notes back that the app may change |

- A note change is visible only when the app may read its group before, after and now. A group's history follows the access to that group.
- `delete_group` no longer says that it can't be undone.

## Web client

### Local copy and sync

- **`db/database.ts`, Dexie version 5:** stores `versions` (`id, revision`), `versionNotes` (`id, versionId, noteId`), `versionGroups` (`id, versionId, groupId`). `history` and its cursor are dropped, so every device downloads the history once again.
- **`sync/history.ts`, `sync/engine.ts` (`pullHistory`):** new versions first, then older pages until the oldest, continuing in the next run when interrupted. Cleanup deletes everything below `floor`; `versionsToDrop` goes away.
- **`restoreGroup`** next to `restoreNote`: brings the group back as an update of its tombstone and puts the chosen notes back in, in one transaction.
- `test/fakeSyncServer.ts` follows the new rules.

### History page

- **Loading (`pages/history.vue`):** only the light list of versions is read at first, and a dot's changes when it is selected. `HistoryTimeline` draws the newest 300 dots and adds more while scrolling left.
- **`utils/historyState.ts`:** `groupPoints`, `versionsByNote` and the "imported" and "no longer kept" cases go away. The "Not synced yet" dot compares each unsynced note and group with its `base`, so it also shows group changes and moves.
- **Note cards (`HistoryChangeCard`):** a move shows as "Work → Home", a pin change as a chip. The group chip shows the group at that time.
- **Group cards (new `HistoryGroupCard`):** name and hidden state, with the same Created, Deleted and Restored chips. Notes that only left or returned with their group are listed on the group's card instead of getting a card each.
- The line under the timeline counts both: "3 notes, 1 group".

### Restore and undo (`HistoryRestoreDialog`, `utils/historyRestore.ts`)

- **Notes:** four checkboxes, all ticked by default: Title, Body (the whole text or checklist), Pin and Group ("Home → Work"). Only those that differ from the note now are shown, and the preview follows the ticks.
- **Groups:** the same with Name and Hidden, and "Put its notes back (12)" for a deleted group.
- **Undo this change** uses the same checkboxes. One whose part was changed again later is off, with the reason, so the others can still be undone.
- If the group no longer exists, its checkbox is off and says so, and the note stays where it is.
- A deleted note always comes back with its title and body, so only Pin and Group have checkboxes there.

## Steps

Work happens on `dev`, one commit or more per step.

1. **P21.1 Server:** tables, recording, conversion, cleanup, download, the existing AI tools moved to the new tables.
2. **P21.2 AI apps:** group tools, `parts`, access rules.
3. **P21.3 Client data:** protocol 3, generated API types, Dexie 5, engine, `restoreGroup`, fake server.
4. **P21.4 History page:** timeline, cards, dialog, English and Hungarian texts.
5. **P21.5 Docs:** README (feature, settings, AI tools), ARCHITECTURE, CHANGELOG, CLAUDE.md, new images (`history*.png` again, plus a group card and the restore dialog) and `images/demo-data.js`.

Each step ends with the formatting pass, then build, type-check and tests. The release (server and web app 1.11.0; the Android app doesn't change) waits for your word, and the plan file is deleted then.

## Verification

- **Server tests** (`HistoryTests`, `MaintenanceTests`, `McpAccessTests`, `McpNoteTests`): grouping across notes and groups, two sessions in turns, delete and restore in the window, taken-back edits, group delete with its notes, a dot surviving logout, trim by dot, `-1`, invalid values, paging both ways, AI access to moved notes and deleted groups.
- **Conversion tests** on a database stopped at the previous migration, then a run on a copy of `dev.db`, comparing the dots with today's page.
- **Client tests:** page order and interruption, the floor, the unsynced dot, restore and undo per part, `restoreGroup` with moved and deleted notes.
- **In the browser** (1280×860 and 375×812, with a second session from PowerShell): every card type, the checkboxes, offline browsing and restoring, a connection lost between the notes and the history, the update from a 1.10.0 page.
- **Size:** a generated database with 10,000 versions, to check the page's opening time, the timeline and the first download, and that the response is compressed.
- **AI tools:** MCP Inspector with `--strict`, with a full, a read-only and a one-group connection.
- **Not checkable here:** the phone, the Android app and the production server.
