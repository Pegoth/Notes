import type { HistoryRecord } from "@/db/database.ts"
import Dexie from "dexie"
import { v7 as uuidv7 } from "uuid"
import { afterEach, describe, expect, it } from "vitest"
import { addNote, editNote, MetaKeys, NotesDatabase, removeNote, restoreNote } from "@/db/database.ts"
import { FakeSyncClient, FakeSyncServer } from "@/test/fakeSyncServer.ts"
import { groupPoints, pointChanges, versionsByNote } from "@/utils/historyState.ts"
import { SyncEngine } from "./engine.ts"
import { versionsToDrop } from "./history.ts"

// fake-indexeddb is loaded by the vitest setup (vite.config.mts)

function version(id: number, noteId: string, kind: HistoryRecord["kind"] = "Edited", revision = id): HistoryRecord {
  return { id, noteId, revision, kind, createdAt: "", updatedAt: "", type: "Text", title: "", text: "", sortKey: "a", pinned: false }
}

describe("versionsToDrop", () => {
  it.each([
    { name: "nothing from the floor up", versions: [version(1, "a"), version(2, "a")], floor: 1, drop: [] },
    { name: "all but the newest version below the floor", versions: [version(1, "a"), version(2, "a"), version(3, "a"), version(4, "a")], floor: 4, drop: [1, 2] },
    { name: "nothing of a live note with a single version below the floor", versions: [version(1, "a"), version(2, "b"), version(3, "b")], floor: 3, drop: [] },
    { name: "a deleted note's whole history below the floor", versions: [version(1, "a"), version(2, "a", "Deleted"), version(3, "b")], floor: 3, drop: [1, 2] },
    { name: "nothing of a deleted note with a single version below the floor", versions: [version(1, "a"), version(2, "a", "Deleted"), version(3, "b")], floor: 2, drop: [] },
    { name: "a delete below the floor, but not the restore after it", versions: [version(1, "a", "Deleted"), version(2, "a", "Restored"), version(3, "b")], floor: 3, drop: [1] },
    { name: "what is before a delete that a restore is compared with", versions: [version(1, "a"), version(2, "a", "Deleted"), version(3, "a", "Restored")], floor: 3, drop: [1] }
  ])("drops $name", ({ versions, floor, drop }) => {
    expect(versionsToDrop(versions, floor).toSorted()).toEqual(drop)
  })
})

interface Device {
  db: NotesDatabase
  client: FakeSyncClient
  engine: SyncEngine
}

const devices: Device[] = []

function device(server: FakeSyncServer): Device {
  const db = new NotesDatabase(`test-${uuidv7()}`)
  const client = new FakeSyncClient(server)
  const engine = new SyncEngine({ db, api: client, lockName: db.name, conflictSuffix: () => " (conflict copy)" })
  const created = { db, client, engine }
  devices.push(created)
  return created
}

async function texts(db: NotesDatabase) {
  return (await db.history.orderBy("id").toArray()).map(version => version.text)
}

afterEach(async() => {
  for (const { db, engine } of devices.splice(0)) {
    await engine.dispose()
    db.close()
    await Dexie.delete(db.name)
  }
})

describe("SyncEngine history", () => {
  it("copies the history of every device's edits", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await addNote(a.db, { type: "Text", text: "1" })
    expect(await a.engine.run()).toBe(true)

    // The same session within the window: one version
    await editNote(a.db, id, { text: "2" })
    expect(await a.engine.run()).toBe(true)
    expect(await b.engine.run()).toBe(true)
    await editNote(b.db, id, { text: "3" })
    expect(await b.engine.run()).toBe(true)
    expect(await a.engine.run()).toBe(true)

    expect(await texts(a.db)).toEqual(["2", "3"])
    expect(await texts(b.db)).toEqual(["2", "3"])
    expect((await a.db.history.toArray()).map(version => [version.kind, version.sessionId])).toEqual([["Created", a.client.sessionId], ["Edited", b.client.sessionId]])
    expect(await a.db.meta.get(MetaKeys.historyCursor)).toMatchObject({ value: server.revision })
    expect(await a.db.meta.get(MetaKeys.historyMergeWithinMinutes)).toMatchObject({ value: 10 })
  })

  it("pulls the history in pages", async() => {
    const server = new FakeSyncServer()
    server.mergeWithinMinutes = 0
    server.historyPageSize = 2
    const a = device(server)
    const id = await addNote(a.db, { type: "Text", text: "0" })
    expect(await a.engine.run()).toBe(true)
    for (let i = 1; i <= 4; i++) {
      await editNote(a.db, id, { text: String(i) })
      expect(await a.engine.run()).toBe(true)
    }

    const b = device(server)
    expect(await b.engine.run()).toBe(true)
    expect(await texts(b.db)).toEqual(["0", "1", "2", "3", "4"])
  })

  it("drops what the server trimmed, a deleted note's latest version included", async() => {
    const server = new FakeSyncServer()
    server.mergeWithinMinutes = 0
    const a = device(server)
    const kept = await addNote(a.db, { type: "Text", text: "kept" })
    const edited = await addNote(a.db, { type: "Text", text: "e1" })
    const gone = await addNote(a.db, { type: "Text", text: "gone" })
    expect(await a.engine.run()).toBe(true)
    await editNote(a.db, edited, { text: "e2" })
    expect(await a.engine.run()).toBe(true)
    await editNote(a.db, edited, { text: "e3" })
    await removeNote(a.db, gone)
    expect(await a.engine.run()).toBe(true)
    expect(await texts(a.db)).toEqual(["kept", "e1", "gone", "e2", "e3", "gone"])

    const b = device(server)
    const expectHistory = async(expected: string[]) => {
      expect(await a.engine.syncNow()).toBe(true)
      expect(await b.engine.syncNow()).toBe(true)
      expect(server.versions.map(version => version.text)).toEqual(expected)
      expect(await texts(a.db)).toEqual(expected)
      expect(await texts(b.db)).toEqual(expected)
    }

    // e2 is the oldest of the three newest; the notes keep their newest version before it too, and the purge leaves the deleted note
    server.trimHistory(3)
    server.purge()
    await expectHistory(["kept", "e1", "gone", "e2", "e3", "gone"])
    expect(server.notes.get(gone)).toMatchObject({ deleted: true })

    // A newer version pushes e1 out
    await editNote(a.db, edited, { text: "e4" })
    expect(await a.engine.run()).toBe(true)
    server.trimHistory(3)
    await expectHistory(["kept", "gone", "e2", "e3", "gone", "e4"])

    // Two more push the delete out, the latest version of a note as it is; the live note keeps its own
    await editNote(a.db, edited, { text: "e5" })
    expect(await a.engine.run()).toBe(true)
    await editNote(a.db, edited, { text: "e6" })
    expect(await a.engine.run()).toBe(true)
    server.trimHistory(3)
    server.purge()
    await expectHistory(["kept", "e3", "e4", "e5", "e6"])
    expect(server.notes.has(gone)).toBe(false)
    expect(await a.db.notes.get(kept)).toBeDefined()

    // The first edit of a note in a long time is still compared with its old version, on both devices and after the next trim
    await editNote(b.db, kept, { text: "kept, edited" })
    expect(await b.engine.run()).toBe(true)
    await expectHistory(["kept", "e3", "e4", "e5", "e6", "kept, edited"])
    server.trimHistory(3)
    await expectHistory(["kept", "e4", "e5", "e6", "kept, edited"])
    for (const { db } of [a, b]) {
      const versions = await db.history.toArray()
      expect(pointChanges(versionsByNote(versions), groupPoints(versions, 0).at(-1)!)).toMatchObject([
        { noteId: kept, kind: "Edited", before: { text: "kept" }, after: { text: "kept, edited" } }
      ])
    }
  })

  it("replaces the copy on a full pull", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    await addNote(a.db, { type: "Text", text: "1" })
    expect(await a.engine.run()).toBe(true)
    await a.db.history.put({ ...(await a.db.history.toArray())[0]!, id: 99, text: "stale" })

    // A cursor ahead of the server: the database was restored
    await a.db.meta.put({ key: MetaKeys.historyCursor, value: 50 })
    expect(await a.engine.syncNow()).toBe(true)
    expect(await texts(a.db)).toEqual(["1"])
  })

  it.each([
    { name: "after the delete synced", synced: true },
    { name: "before the delete synced", synced: false }
  ])("restores a deleted note with its own id $name", async({ synced }) => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await addNote(a.db, { type: "Text", title: "T", text: "content" })
    expect(await a.engine.run()).toBe(true)
    expect(await b.engine.run()).toBe(true)
    await removeNote(a.db, id)
    if (synced) {
      expect(await a.engine.run()).toBe(true)
      expect(await a.db.notes.get(id)).toBeUndefined()
    }

    const deleted = (await a.db.history.toArray()).find(version => version.kind === "Deleted")
    const revision = deleted?.revision ?? 0
    expect(await restoreNote(a.db, id, revision, { groupId: null, type: "Text", title: "T", text: "content", items: null, sortKey: "a", pinned: false })).toBe(true)
    expect(await restoreNote(a.db, id, revision, { groupId: null, type: "Text", title: "T", text: "content", items: null, sortKey: "a", pinned: false })).toBe(false)
    expect(await a.engine.run()).toBe(true)
    expect(await b.engine.run()).toBe(true)

    expect(await b.db.notes.get(id)).toMatchObject({ deleted: false, text: "content", dirty: 0 })
    expect(await a.db.notes.get(id)).toMatchObject({ deleted: false, dirty: 0 })
    expect((await b.db.history.toArray()).map(version => version.kind)).toEqual(synced ? ["Created", "Deleted", "Restored"] : ["Created"])
  })

  it("keeps syncing notes when the history fails", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    a.client.historyOffline = true
    const id = await addNote(a.db, { type: "Text", text: "1" })

    expect(await a.engine.run()).toBe(true)
    expect(await a.db.history.count()).toBe(0)
    expect(await b.engine.run()).toBe(true)
    expect(await b.db.notes.get(id)).toMatchObject({ text: "1" })

    a.client.historyOffline = false
    expect(await a.engine.run()).toBe(true)
    expect(await texts(a.db)).toEqual(["1"])
  })
})
