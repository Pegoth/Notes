import type { HistoryRecord, NoteRecord } from "@/db/database.ts"
import { describe, expect, it } from "vitest"
import { groupPoints, pointChanges, unsyncedChanges, versionsByNote } from "./historyState.ts"

const start = Date.parse("2026-12-18T10:00:00Z")

function at(minutes: number) {
  return new Date(start + minutes * 60_000).toISOString()
}

interface VersionOptions {
  kind?: HistoryRecord["kind"]
  session?: number | null
  from?: number
  to?: number
  text?: string
}

function version(id: number, noteId: string, { kind = "Edited", session = 1, from = id, to = from, text = `v${id}` }: VersionOptions = {}): HistoryRecord {
  return {
    id,
    noteId,
    revision: id,
    kind,
    sessionId: session,
    createdAt: at(from),
    updatedAt: at(to),
    type: "Text",
    title: noteId,
    text,
    sortKey: "a",
    pinned: false
  }
}

function keys(versions: HistoryRecord[]) {
  return groupPoints(versions, 10).map(point => point.versions.map(v => v.id))
}

describe("groupPoints", () => {
  it("joins a session's versions across notes within the window", () => {
    expect(keys([version(1, "a", { from: 0, to: 5 }), version(2, "b", { from: 14 }), version(3, "a", { from: 30 })])).toEqual([[1, 2], [3]])
  })

  it("splits on another session", () => {
    expect(keys([version(1, "a", { session: 1 }), version(2, "b", { session: 2 }), version(3, "a", { session: 1 })])).toEqual([[1], [2], [3]])
  })

  it("never joins versions without a session", () => {
    expect(keys([version(1, "a", { session: null }), version(2, "b", { session: null })])).toEqual([[1], [2]])
  })

  it("joins the imported versions into one point", () => {
    const points = groupPoints([version(1, "a", { kind: "Imported", session: null }), version(2, "b", { kind: "Imported", session: null }), version(3, "a")], 10)
    expect(points.map(point => [point.kind, point.versions.length])).toEqual([["imported", 2], ["change", 1]])
  })

  it("keeps the latest end of a point", () => {
    const [point] = groupPoints([version(1, "a", { from: 0, to: 9 }), version(2, "b", { from: 3 })], 10)
    expect([point!.start, point!.end]).toEqual([at(0), at(9)])
  })
})

describe("pointChanges", () => {
  function changes(versions: HistoryRecord[], pointIndex = -1) {
    const point = groupPoints(versions, 10).at(pointIndex)!
    return pointChanges(versionsByNote(versions), point).map(change => ({ id: change.noteId, kind: change.kind, before: change.before?.text, after: change.after?.text }))
  }

  it("compares an edit with the note's previous version", () => {
    expect(changes([version(1, "a", { kind: "Created", session: 1, text: "x" }), version(2, "a", { session: 2, text: "y" })])).toEqual([
      { id: "a", kind: "Edited", before: "x", after: "y" }
    ])
  })

  it("shows a created note without a before", () => {
    expect(changes([version(1, "a", { kind: "Created", text: "x" })])).toEqual([{ id: "a", kind: "Created", before: undefined, after: "x" }])
  })

  it("shows a delete with the content it had", () => {
    expect(changes([version(1, "a", { session: 1, text: "x" }), version(2, "a", { kind: "Deleted", session: 2, text: "x" })])).toEqual([
      { id: "a", kind: "Deleted", before: "x", after: undefined }
    ])
  })

  it("compares a restore with the deleted content", () => {
    const versions = [version(1, "a", { kind: "Deleted", session: 1, text: "x" }), version(2, "a", { kind: "Restored", session: 2, text: "z" })]
    expect(changes(versions)).toEqual([{ id: "a", kind: "Restored", before: "x", after: "z" }])
  })

  it("shows a delete and a restore in one point as restored", () => {
    const versions = [
      version(1, "a", { session: 1, text: "x" }),
      version(2, "a", { kind: "Deleted", session: 2, from: 20, text: "x" }),
      version(3, "a", { kind: "Restored", session: 2, from: 21, text: "x" })
    ]
    expect(changes(versions)).toEqual([{ id: "a", kind: "Restored", before: "x", after: "x" }])
  })

  it("doesn't call an edit or a restore created when the older versions are gone", () => {
    expect(changes([version(1, "a", { text: "x" })])).toEqual([{ id: "a", kind: "Edited", before: undefined, after: "x" }])
    expect(changes([version(1, "a", { kind: "Restored", text: "x" })])).toEqual([{ id: "a", kind: "Restored", before: undefined, after: "x" }])
  })

  it("compares a restore with the delete in the same point when the older versions are gone", () => {
    expect(changes([version(1, "a", { kind: "Deleted", text: "x" }), version(2, "a", { kind: "Restored", text: "z" })])).toEqual([
      { id: "a", kind: "Restored", before: "x", after: "z" }
    ])
  })

  it("takes each note's last version in the point", () => {
    const versions = [
      version(1, "a", { session: 1, text: "old" }),
      version(2, "a", { session: 2, from: 20, text: "mid" }),
      version(3, "b", { kind: "Created", session: 2, from: 22, text: "b" }),
      version(4, "a", { kind: "Deleted", session: 2, from: 25, text: "mid" })
    ]
    expect(changes(versions)).toEqual([
      { id: "a", kind: "Deleted", before: "mid", after: undefined },
      { id: "b", kind: "Created", before: undefined, after: "b" }
    ])
  })

  it("shows imported notes as they were", () => {
    expect(changes([version(1, "a", { kind: "Imported", session: null, text: "x" })])).toEqual([{ id: "a", kind: "Imported", before: undefined, after: "x" }])
  })
})

describe("unsyncedChanges", () => {
  function note(id: string, text: string, dirty: 0 | 1 = 1, deleted = false) {
    return { id, dirty, deleted, groupId: null, type: "Text", title: id, text, items: null, sortKey: "a", pinned: false } satisfies Partial<NoteRecord>
  }

  it("lists dirty notes whose content differs from their latest version", () => {
    const byNote = versionsByNote([version(1, "a", { text: "x" }), version(2, "b", { text: "y" }), version(3, "c", { text: "z" }), version(4, "d", { kind: "Deleted", text: "w" })])
    const notes = [note("a", "x2"), note("b", "y"), note("c", "z2", 0), note("d", "w2"), note("e", "new"), note("a2", "", 1, true)]
    expect(unsyncedChanges(byNote, notes).map(change => [change.noteId, change.kind])).toEqual([["a", "Edited"], ["d", "Restored"], ["e", "Created"]])
  })

  it("lists a local delete of a note the history has", () => {
    const byNote = versionsByNote([version(1, "a", { text: "x" })])
    expect(unsyncedChanges(byNote, [note("a", "", 1, true)]).map(change => [change.kind, change.before?.text])).toEqual([["Deleted", "x"]])
  })
})
