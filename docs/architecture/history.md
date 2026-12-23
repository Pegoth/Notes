# History

A version is a group of changes, like a commit that makes itself: everything one session changed in notes and groups until it paused. The server does the grouping, so every device shows the same dots.

## Recording

Versions are written in the push's transaction (`SyncService.Record`, `FindVersion`):
- What counts: creating, deleting and restoring; a note's title, type, text, entries (text, ticks, structure, order), pin and group; a group's name and `HiddenFromHome`. The order of notes and groups, and collapsing, don't. The sort key is stored with each change, though, so what was deleted comes back in its place.
- A push writes at most one version. It continues the user's **newest** version when that one is of the same session and ended at most `History:MergeWithinMinutes` (10) ago. Otherwise, or when the push deletes or restores something that version already holds, or deletes a group of a note it holds, it starts a new one. So two devices that edit in turns alternate, and what was just edited can be restored after its delete.
- A change of something the version already holds keeps its `Before` and replaces its `After`. When both are then the same, the change becomes `Unchanged`: the clients skip it, and it isn't counted in `NoteCount` and `GroupCount`. A version with both at 0 is hidden.
- Created and Restored have no `Before`, Deleted has no `After`. Deleting a group records the group and, as edits, the notes that lose it.
- A change of a shared note by another user is a version of its own in each other's history, with `AuthorId` and `AuthorName` instead of a session and nothing about the author's device. One author's changes are grouped by time like a session's.
- A body that didn't change is stored once: `After` then has neither `Text` nor `Items`, in the database and in the download. `HistoryMaps` and `utils/historyState.ts` fill it in.

## Download

`GET /api/History` (`HistoryService`) runs in a deferred transaction like the pull, and returns `versions` (without content), `notes` and `groups` (the changes), `more`, and the user's `HistoryFloor` as `floor`.
- `since=<cursor>`: the versions with `Revision > since`, oldest first, with only the changes written since then, so a growing version isn't downloaded again on every pause in typing. `cursor` is the page's last revision, or `SyncRevision` on the last page.
- `since=0`, or a cursor ahead of the server (`full`: replace the copy): the **newest** page. `before=<version id>` then continues towards the oldest, without a cursor.
- A page has at most 200 versions and about 4 million characters, and never splits a version. A negative cursor is 400.
- The responses are compressed (Zstandard, Brotli or gzip), the only ones that are. The session cookie is `SameSite=Strict`, so no other site can make a browser request them and measure their size.

## Conversion

History from before 1.11 is converted once (`Utils/HistoryConversion.cs`): the migration of 1.11 leaves the old table `NoteVersions` (snapshots of single notes), and the first start turns its rows into versions and drops it, in one transaction. It groups the rows by session and time like the recording; rows whose session is gone are matched by device. Old `Imported` rows, and edits without anything before them, only become the `Before` of the note's next change. Moves and pins between two old rows aren't shown, because nobody knows when they happened.

## History page

`pages/history.vue` reads the local copy, so it works offline. It is the only way into the history: the note editor has no History button.

- **Loading:** only the list of versions is read at first; the changes of a version are read when it is selected (`useLiveQueryFor`), so a long history opens fast.
- **Dots** (`HistoryTimeline`): one per version that isn't hidden, plus a hollow "Not synced yet" dot at the end while there are unsynced changes. They are grouped into day segments that end at the right edge, coloured by device label (the author's name for a change of a shared note by another user, the device name, else `describeUserAgent`, as in the Sessions list; a fixed list of colours, in order of first appearance), and form a radio group (arrow keys, Home, End). The newest 300 are drawn, and 300 more whenever it is scrolled to the left end. It starts at the newest dot and follows new ones until another dot is picked; a line under it names the selected dot's device, time and number of notes and groups (rather than a tooltip on every dot, which would mean hundreds of overlays and a long press on phones).
- **Changes** (`utils/historyState.ts`): `versionChanges` turns a version's rows into note and group changes, fills in the bodies that are stored once, and skips `Unchanged`. `unsyncedChanges` makes the same from the dirty records against their `base`. A note that only left with its deleted group, or came back with a restored one, is listed on the group's card instead of having its own.
- **Cards:** `HistoryChangeCard` (notes) and `HistoryGroupCard` share the shell `HistoryCard`, and use the notes' grid, the device's view mode and its card width. The card height is only their maximum, because many changes (most of a group's) are short. Created, Deleted (all red, on a red-tinted card) and Restored ones have a chip; an edit shows in its diff, a pin as a chip, a move as "Work → Home". A restored note is shown plainly, because it has nothing to compare with.
- **Diffs** (`utils/noteDiff.ts`): text by line with `diffComm`, a line replaced by one sharing a word shown changed in place with its words marked (words, spaces and punctuation compared apart); checklists by entry id in the newer order, removed entries where they were, with text, tick and move marks (a move: another parent, or outside the longest common order); collapsing isn't a change; a type change is the old content removed and the new added. `HistoryDiff` draws raw text (tags as typed, never `v-html`) and folds runs of unchanged rows, which a click opens.

### Restoring

A plan (`RestorePlan`, in `utils/historyRestore.ts`; the dialog is `HistoryRestoreDialog`) has the state now, the target state and the parts that differ: title, body, pin and group of a note, name and home page setting of a group. Each part is a checkbox, ticked at first, and the preview follows them. A part that can't be taken is shown unticked with the reason: a later edit changed it too, or the group is gone.
- **Undo this change** (`planNoteUndo`, `planGroupUndo`; Edited cards of live notes and groups only, since undoing a creation would be a delete, which the notes view does): the target is the state before the change, a part blocked when it was changed again since. The body is merged instead (`undoBody`): `mergeNote` with base = the note after the change, local = the note now, server = the note before it. It is blocked when later edits changed the same or adjacent lines, an entry that the change added, removed, edited or ticked (the checklist merge would keep those silently), or the type. When every part is blocked, the dialog offers **Restore this version** instead.
- **Read-only notes:** both plans block the title and the body (`readOnly`), so only the pin and the group can be restored.
- **Restore this version** (`planNoteRestore`, `planGroupRestore`) takes the state after the change, the body as a whole.
- **What was deleted:** any card of a note or group that isn't live brings it back, with its title and body (or name) always, so only the other parts have checkboxes. `restoreNote` and `restoreGroup` (`db/database.ts`) undo an unconfirmed local delete in place, or add the record with its own id, its sort key and a tombstone `base` at the delete's revision, so the push is an update of the tombstone, which the server records as Restored. A restored group takes back the notes that its delete left without a group and that are still live and without one. Something the server has removed meanwhile (the device was offline) is created again; one another device restored first conflicts and merges as usual.
- The result is an ordinary local edit, so it syncs and becomes a version of its own. The order stays.
