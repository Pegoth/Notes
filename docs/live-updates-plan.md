# P27: Live updates (changes show at once on your other open devices)

The plan the user approved on 2026-12-23 ("you" is the user, "I" is Claude Code). Its decisions are folded into the other docs, which win where they differ.

## Progress

| Step | State |
|---|---|
| P27.1 server: the setting and the connection | done |
| P27.2 web app: the connection | done |
| P27.3 web app: the open editor | done |
| P27.4 finish | done, not released |

**Known so far:**
- On the dev stack a change shows on another open page about 50 ms after the pause (measured in the page itself).
- The connection ends at once when the server stops, so it doesn't hold up a stop.
- With a short pause the icon also flipped between "waiting" and "synced" on the device where someone types slowly (46 changes in 10 seconds at 250 ms). So it now goes back to "synced" only after a second without another edit, which the plan didn't mention.
- When a waiting server version can be merged after all (a newer one fits), the note is sent in the same run; before, its edits would have waited for the next regular sync.
- A changed entry in a list of 2000 draws only itself again (51 ms in the dev build instead of 535 ms for all rows).
- From the change to the other page: about 1.6 s with the default pause, 0.57 s with 500 and 0.32 s with 250. With three pages open and one typing for 15 seconds, 250 made 29 syncs on each page, without a 429.

## Context

Today a device finds out about changes made elsewhere only by asking: once a minute while Notes is visible, and when you come back to it. With Notes open on the PC and the phone, a change can take a minute to show on the other one. You want it to arrive at once while Notes is open on both, and nothing to change while the app is closed.

You decided:
- **A note that is open in the editor updates live too**, without disturbing your typing.
- **A device still sends its changes once you pause**, 1.5 seconds after the last edit. That time becomes a setting of the server (`appsettings.json` or an environment variable).
- **The default stays 1500**, and you set a lower value on your Unraid server. I remind you of it when you ask for the release.

The result will be on `dev`, ready to release as server and web app 1.17.0. The Android app needs no new version, because it shows the server's web app.

## How it will work

Every visible Notes page keeps one connection to the server open. When something changed, the server sends a short message over it ("your notes are at revision 1234"), and the page then runs its normal sync. The message contains nothing of the notes, so merging, conflict copies and History work as they do now, and a lost message does no harm.

| Situation | What happens |
|---|---|
| Notes is visible on two devices and you change something on one | It is sent after the pause and then shows on the other right away: cards, ticks, order, groups, dashboards, History. What an AI app changes has no pause. |
| The same note is open in the editor on the other device | The change appears in the open note. If you are typing there, it waits until you stop for a second. The cursor and the selection keep their place in the text. |
| Both devices changed the same or neighbouring lines of a text before syncing | As today: the other version waits until you close the note, and yours becomes a conflict copy. Checklists merge entry by entry, so they don't have this. |
| The note you have open is deleted on the other device | The editor closes and says why. If it has changes that weren't sent yet, the note stays, as today. |
| Notes is in a hidden tab or a minimised window, or the phone's screen is off | No connection. It catches up the moment you look at it, as today. |
| The Android app is closed | As today: only the widgets' own refresh runs. |
| No network, a server restart, or a proxy that blocks the connection | The page reconnects by itself, and the sync every minute stays as the safety net. |
| You log out or erase a device while Notes is open on it | It happens at once instead of within a minute. |

**One limit:** browsers drop the undo steps of a text field when its text is replaced. So Ctrl+Z probably can't go back past a change that arrived in the text you are editing. History can.

**The setting** is `Sync:SendAfterMilliseconds`, or `Sync__SendAfterMilliseconds` as an environment variable, with 1500 as the default. It is the time after the last edit at which a device sends its changes, for all users and every kind of edit. Open pages take over a new value with their next sync.
- **The lowest value is 250,** the highest 60000. Anything else stops the server's start with a message, like the other settings. Below 250 nearly every keystroke would be a sync of its own, and three open devices would reach the server's limit of 30 requests a second per user. This is my choice, so say if you'd rather have another range.
- **For your server I'd start with 500.** The checks below also run with 500 and 250, so you'll have measured times to choose by.

## Steps

### P27.1: server (`Notes.API`)

- **The setting:** `Models/Configs/SyncConfig.cs`, registered and checked in `Program.cs` like `HistoryConfig`, with the default as a constant in `Services/SyncService.cs`. `Pull` returns the value in `SyncPullResponse.SendAfterMilliseconds`, because every sync reads that response anyway.
- **Who to tell:** `Services/SyncNotifier.cs` with `Interfaces/ISyncNotifier.cs` (new, a singleton in memory) knows the open connections of each user.
  - `SyncService.Push` signals the user's connections after its commit, when something was applied (`push.NewRevision`). AI apps save through the same method, so their edits are covered.
  - `SessionService.InvalidateCache()` signals every connection. Each logout, erase, password change and deleted user already calls it after saving.
- **The connection:** `GET /api/Sync/Events` in `Controllers/SyncController.cs`, as Server-Sent Events: an ordinary response that stays open. .NET 11 brings the writer (`SseFormatter`), so there is no new package.
  - The message `{ "revision": 1234 }` goes out at once, after every signal, and every 25 seconds, which keeps proxies from cutting a quiet connection and lets the page notice a dead one.
  - Before each message, one small query reads the user's `SyncRevision` and checks that the session still exists, hasn't expired and isn't waiting to be erased. If it fails, the connection ends.
  - It also ends when the server stops (`ApplicationStopping`), or open pages would hold up a container update.
  - At most 50 connections per user. More get 429 and keep the sync every minute.
- **Proxies:** the response header `X-Accel-Buffering: no` tells nginx to pass each message on at once. SWAG's standard `proxy.conf` doesn't override that and allows 240 seconds of silence, so you shouldn't have to change anything.
- **Monitoring:** the request is left out of the request metrics (`[DisableHttpMetrics]`) and the traces (the filter in `Program.cs`), where one that lasts hours would distort the numbers.
- The sync protocol stays at 6: a page that isn't updated yet simply doesn't connect.
- **The reminder for your Unraid server** goes into CLAUDE.md in this first commit, next to the line about production. Every conversation reads that file, so it also comes up when you ask for the release in a new one. It stays there until you say that the value is set.

### P27.2: web app, the connection (`Notes.Client/src`)

- `services/syncEvents.ts` (new) opens the browser's `EventSource`. `sync/liveUpdates.ts` (new, testable without a browser) decides when: only while signed in, visible and online.
  - When the connection ends or is silent for 60 seconds, the page syncs once, then connects again: after 2 seconds at first, at most 5 minutes later, and at once when it comes back online or into view.
  - That sync is needed because `EventSource` doesn't say why it failed. A normal sync does: the session ended, the device has to be erased, or the server is away. The existing code already handles each of these.
- `sync/engine.ts`:
  - `announce(revision)` (new) waits for a running sync, then syncs only when this device isn't at that revision. So a device's own changes don't cause a second sync.
  - `schedule()` uses the pause from the last pull. The constant `EDIT_DELAY` stays as the value until the first one.
- `stores/sync.ts` starts and stops both together, and `models/api.ts` is generated again.
- **A steady sync icon:** today every sync shows "Syncing…" for a moment. With a short pause the icon would flicker while you type, and on the other device too. A new flag in `stores/sync.ts` shows it at once when you press the button, otherwise only when a sync takes longer than half a second. `SyncStatus.vue` and `SettingsSync.vue` use the flag instead of the status, which stays as it is for the widgets' data (`services/native.ts`).

### P27.3: web app, the open editor

Today the sync keeps a server version of an open note aside until the editor closes (`pendingServer`), and the editor saves the whole text at every keystroke. If only the first changed, a keystroke could overwrite what had just arrived, so both change.

- `sync/engine.ts`: `applyServerVersion` merges into an open note at once. Only a version that would need a conflict copy still waits for the editor to close. `dropMissing` loses its special case for open notes.
- `utils/textRebase.ts` (new, pure): carries an edit or a cursor position over to a newer version of the text, using the line differences of `node-diff3`, which is already in use. A keystroke never removes what another device wrote before it was shown here.
- `components/NoteEditorDialog.vue`:
  - **Saving:** `setText` and `setItems` apply the edit to the stored note as a change of what was shown, with `textRebase` for texts and the sync's own `mergeChecklist` (`sync/checklistMerge.ts`) for checklists. The title, group and pin already are changes of one field.
  - **Showing:** the record watcher takes changes over unless you are typing (until 1 second after the last key, or 3 while a phone keyboard still has a word open), moving an entry, or have the link or slider dialog open. Then it puts the cursor, selection and focus back, with a new helper in `utils/caret.ts`.
  - **Deleted elsewhere:** the editor closes with a message, in English and Hungarian.
  - A new note left empty is discarded only if it is also empty in the database (`removeNote` in `db/database.ts`), since another device may have filled it.
- `components/ChecklistEditor.vue` and `ChecklistPreview.vue` report a drag, as `NotesGrid.vue` does, so the entries don't change under your finger. The notes grid, the lists in Settings and the dashboard already wait for the end of a drag.

### P27.4: finish

- **Docs**, each in the commit of the step it describes: README (a feature bullet, the setting, "Behind a reverse proxy", "The web app"), ARCHITECTURE (API, sync protocol, sync engine, editor), CHANGELOG and CLAUDE.md. DEVELOPMENT gets a note that Playwright's `networkidle` never comes while a page is connected.
- **Images:** `live-updates.png` and `live-updates-phone.png`, the same note on the PC and the phone.
- The formatting pass, then build, type-check, lint and all tests.
- **Commits** go to `dev`, one or more per step. After approval this plan goes into the repo as `docs/live-updates-plan.md` with a Progress section, and at the end I ask whether to delete it. Nothing is merged or released until you say so.

## How it is checked

- **Server tests** (`dotnet test Notes.API.Tests/Notes.API.Tests.csproj`), in a new `SyncEventTests.cs`:
  - A message comes at once, after another session's push and after an AI app's edit. None comes for conflicts, changes without effect, or other users' changes.
  - The connection ends after a logout, an erase, a password change and an expired session. The server stops quickly while one is open.
  - 401 without a session and for the tokens of widgets and AI apps, 429 past the limit.
  - The setting: its default, a changed value in the pull, and refused values.
- **Client tests** (`bun run test`):
  - `liveUpdates`: connecting, hiding, going offline, reconnecting, silence.
  - `engine`: `announce`, the pause from the server, open notes merging or waiting. The test "keeps server changes to a note open in the editor until it closes" changes with the rule, and `test/fakeSyncServer.ts` gets the new field.
  - `textRebase`: a table of edits and cursor positions, with lines added above, below and at the cursor, changed lines, deletions and emoji.
- **Browser** (Playwright, headless), with two sessions at 1280×860 and 375×812, measuring the time from the last key to the other screen:
  - Cards, ticks, moves, groups, dashboards, deletes, History, and an AI app's edit.
  - The same note open on both: typing in different lines and in the same line, a checklist, moving an entry while a change arrives, a word being composed, and the link dialog open.
  - A hidden page, offline and back, a server restart, a blocked connection, and a log out and an erase from the other session.
  - One device alone makes no more syncs than today.
  - Once more with the pause at 500 and at 250, because your server will use a lower one: three open pages while one types, without a 429 and with a steady sync icon.
  - The `publish:local` build without a violation of the content security policy.
- **Emulator:** changes arrive while the app is open, and typing with the phone keyboard isn't disturbed. Home and a dark screen close the connection, and the widgets refresh as before.
- **Your server and phone:** see below.

## What I need from you

- **A check through SWAG,** the one thing I can't test here. Open Notes on the PC and the phone, change something on one, and see whether the other shows it within about two seconds, at home and over mobile data. This can be before the release, with a manual run of `build_deploy.yml` on `dev`, or right after it. If it takes up to a minute, something between holds the messages back, and I look into it.
- **The pause on your Unraid server.** When you ask for the release, my answer includes these steps:
  1. Docker → the Notes container → Edit → "Add another Path, Port, Variable, Label or Device".
  2. Config Type `Variable`, Key `Sync__SendAfterMilliseconds`, Value for example `500`.
  3. Add, then Apply, together with the update to 1.17.0. An older version ignores the variable, so the order doesn't matter.

## Not part of this

- Updating an app that is closed, or a hidden tab. A closed app would need Google's push service.
- Showing where the other device is typing.
