import type { GroupRecord, NoteRecord, VersionGroupRecord, VersionNoteRecord } from "@/db/database.ts"
import type { GroupSnapshotData, NoteSnapshotData, VersionChangeKind } from "@/models/api.ts"
import type { NoteFields } from "@/sync/merge.ts"
import { describe, expect, it } from "vitest"
import { unsyncedChanges, versionChanges } from "./historyState.ts"

function note(values: Partial<NoteSnapshotData> = {}): NoteSnapshotData {
  return { type: "Text", title: "T", text: "x", items: null, groupId: null, sortKey: "a", pinned: false, ...values }
}

function group(values: Partial<GroupSnapshotData> = {}): GroupSnapshotData {
  return { name: "Work", hiddenFromHome: false, sortKey: "a", ...values }
}

let nextId = 1

function noteRow(noteId: string, kind: VersionChangeKind, before: NoteSnapshotData | null, after: NoteSnapshotData | null): VersionNoteRecord {
  return { id: nextId++, versionId: 1, noteId, revision: 1, kind, before, after }
}

function groupRow(groupId: string, kind: VersionChangeKind, before: GroupSnapshotData | null, after: GroupSnapshotData | null): VersionGroupRecord {
  return { id: nextId++, versionId: 1, groupId, revision: 1, kind, before, after }
}

describe("versionChanges", () => {
  it("keeps the order of the changes and leaves out what was taken back", () => {
    const rows = [noteRow("a", "Created", null, note()), noteRow("b", "Unchanged", note(), note({ text: null })), noteRow("c", "Deleted", note(), null)]
    const { notes, groups } = versionChanges([groupRow("g", "Unchanged", group(), group())], rows.toReversed())
    expect(notes.map(change => [change.noteId, change.kind])).toEqual([["a", "Created"], ["c", "Deleted"]])
    expect(groups).toEqual([])
  })

  it("fills in a body that is stored once", () => {
    const items = [{ id: "1", text: "x", checked: false, collapsed: false, children: [] }]
    const { notes } = versionChanges([], [
      noteRow("a", "Edited", note({ text: "x" }), note({ text: null, pinned: true })),
      noteRow("b", "Edited", note({ type: "Checklist", text: null, items }), note({ type: "Checklist", text: null, items: null, title: "New" })),
      noteRow("c", "Edited", note({ text: "x" }), note({ text: "" }))
    ])
    expect(notes[0]).toMatchObject({ before: { text: "x", pinned: false }, after: { text: "x", pinned: true } })
    expect(notes[1]).toMatchObject({ after: { title: "New", text: null, items } })
    expect(notes[2]).toMatchObject({ after: { text: "" } })
  })

  it("lists the notes that only left with their group on the group", () => {
    const { groups, notes } = versionChanges([groupRow("g", "Deleted", group(), null)], [
      noteRow("a", "Edited", note({ title: "A", groupId: "g" }), note({ title: "A", text: null })),
      noteRow("b", "Edited", note({ title: "B", groupId: "g" }), note({ title: "B", text: "edited" })),
      noteRow("c", "Edited", note({ title: "C", groupId: "other" }), note({ title: "C", text: null })),
      noteRow("d", "Deleted", note({ title: "D", groupId: "g" }), null)
    ])
    expect(groups).toMatchObject([{ groupId: "g", kind: "Deleted", before: { name: "Work" }, after: null, notes: [{ id: "a", title: "A" }] }])
    expect(notes.map(change => change.noteId)).toEqual(["b", "c", "d"])
  })

  it("lists the notes that came back with their group on the group", () => {
    const { groups, notes } = versionChanges([groupRow("g", "Restored", null, group()), groupRow("h", "Edited", group(), group({ name: "Job" }))], [
      noteRow("a", "Edited", note({ title: "A" }), note({ title: "A", text: null, groupId: "g" })),
      noteRow("b", "Edited", note({ groupId: "h" }), note({ text: null, groupId: "g" })),
      noteRow("c", "Edited", note(), note({ text: null, groupId: "h" }))
    ])
    expect(groups.map(change => change.notes)).toEqual([[{ id: "a", title: "A" }], []])
    expect(notes.map(change => change.noteId)).toEqual(["b", "c"])
  })
})

describe("unsyncedChanges", () => {
  const sync = { sharedBy: null, sharing: null, createdAt: "", updatedAt: "", localVersion: 1, serverRevision: 1, sent: null, pendingServer: null, syncError: null }

  function localNote(id: string, now: Partial<NoteFields>, base: Partial<NoteFields> | null, dirty: 0 | 1 = 1): NoteRecord {
    const fields = { ...note(), text: "x", items: null, groupId: null, deleted: false }
    return { ...sync, id, dirty, ...fields, ...now, base: base && { ...fields, ...base } }
  }

  function localGroup(id: string, now: Partial<GroupRecord>, base: Partial<GroupRecord> | null): GroupRecord {
    const fields = { ...group(), deleted: false }
    return { ...sync, id, dirty: 1, ...fields, ...now, base: base && { ...fields, ...base } }
  }

  it("compares the unsynced notes with their last synced state", () => {
    const tombstone = { deleted: true, title: "", text: null }
    const { notes } = unsyncedChanges([], [
      localNote("new", {}, null),
      localNote("edited", { text: "y" }, {}),
      localNote("moved", { groupId: "g" }, {}),
      localNote("pinned", { pinned: true }, {}),
      localNote("deleted", tombstone, { text: "old" }),
      localNote("restored", {}, tombstone),
      localNote("synced", { text: "y" }, {}, 0),
      localNote("reordered", { sortKey: "b" }, {}),
      localNote("deleted twice", tombstone, tombstone),
      localNote("never synced", tombstone, null)
    ])
    expect(notes.map(change => [change.noteId, change.kind])).toEqual([
      ["new", "Created"],
      ["edited", "Edited"],
      ["moved", "Edited"],
      ["pinned", "Edited"],
      ["deleted", "Deleted"],
      ["restored", "Restored"]
    ])
    expect(notes[4]).toMatchObject({ before: { text: "old" }, after: null })
  })

  it("compares the unsynced groups, and lists a deleted one's notes", () => {
    const { groups, notes } = unsyncedChanges([
      localGroup("renamed", { name: "Job" }, {}),
      localGroup("hidden", { hiddenFromHome: true }, {}),
      localGroup("reordered", { sortKey: "b" }, {}),
      localGroup("deleted", { deleted: true, removedNoteIds: ["a", "gone"] }, {}),
      localGroup("restored", {}, { deleted: true, name: "" })
    ], [
      localNote("a", { title: "A" }, { title: "A" }, 0),
      localNote("b", { title: "B", groupId: "restored" }, { title: "B" }),
      localNote("gone", { deleted: true, title: "" }, { deleted: true })
    ])
    expect(groups.map(change => [change.groupId, change.kind, change.notes])).toEqual([
      ["renamed", "Edited", []],
      ["hidden", "Edited", []],
      ["deleted", "Deleted", [{ id: "a", title: "A" }]],
      ["restored", "Restored", [{ id: "b", title: "B" }]]
    ])
    expect(notes).toEqual([])
  })
})
