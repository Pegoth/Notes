import Dexie from "dexie"
import { v7 as uuidv7 } from "uuid"
import { afterEach, describe, expect, it } from "vitest"
import { addGroup, addNote, editGroup, editNote, MetaKeys, NotesDatabase, removeGroup, removeNote, restoreGroup, restoreNote } from "@/db/database.ts"
import { FakeSyncClient, FakeSyncServer } from "@/test/fakeSyncServer.ts"
import { SyncEngine } from "./engine.ts"

// fake-indexeddb is loaded by the vitest setup (vite.config.mts)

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

// What each version did to notes, oldest first: the text before and after
async function texts(db: NotesDatabase) {
  return (await db.versionNotes.orderBy("id").toArray()).map(change => [change.before?.text ?? null, change.after?.text ?? null])
}

async function versionIds(db: NotesDatabase) {
  return (await db.versions.toCollection().primaryKeys()).toSorted((a, b) => a - b)
}

async function oldest(db: NotesDatabase) {
  return (await db.meta.get(MetaKeys.historyOldest))?.value
}

/**
 * A server that never merges, with a note that was created with "0" and edited to "1", "2"... in versions of their own.
 */
async function withVersions(count: number) {
  const server = new FakeSyncServer()
  server.mergeWithinMinutes = 0
  server.historyPageSize = 2
  const a = device(server)
  const id = await addNote(a.db, { type: "Text", text: "0" })
  expect(await a.engine.run()).toBe(true)
  for (let i = 1; i < count; i++) {
    await editNote(a.db, id, { text: String(i) })
    expect(await a.engine.run()).toBe(true)
  }

  return { server, a, id }
}

async function expectSameHistory(server: FakeSyncServer, db: NotesDatabase) {
  expect(await versionIds(db)).toEqual(server.versions.map(version => version.id))
  expect(await db.versionNotes.orderBy("id").toArray()).toEqual(server.versionNotes)
  expect(await db.versionGroups.orderBy("id").toArray()).toEqual(server.versionGroups)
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

    // The same session within the window: one version, updated in place
    await editNote(a.db, id, { text: "2" })
    expect(await a.engine.run()).toBe(true)
    expect(await b.engine.run()).toBe(true)
    await editNote(b.db, id, { text: "3" })
    expect(await b.engine.run()).toBe(true)
    expect(await a.engine.run()).toBe(true)

    expect(await texts(a.db)).toEqual([[null, "2"], ["2", "3"]])
    await expectSameHistory(server, a.db)
    await expectSameHistory(server, b.db)
    expect(await a.db.meta.get(MetaKeys.historyCursor)).toMatchObject({ value: server.revision })
    expect(await oldest(a.db)).toBeNull()
  })

  it("holds notes and groups in one version, and only what changed since the last pull comes again", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const group = await addGroup(a.db, "Work")
    const id = await addNote(a.db, { type: "Text", text: "1", groupId: group })
    expect(await a.engine.run()).toBe(true)
    const cursor = server.revision
    await editGroup(a.db, group, { name: "Job" })
    expect(await a.engine.run()).toBe(true)

    const response = server.history({ since: cursor })
    expect(response.versions).toMatchObject([{ noteCount: 1, groupCount: 1 }])
    expect(response.notes).toEqual([])
    expect(response.groups).toMatchObject([{ kind: "Created", after: { name: "Job" } }])

    await expectSameHistory(server, a.db)
    expect(await a.db.versionNotes.toArray()).toMatchObject([{ noteId: id, kind: "Created", after: { groupId: group } }])
  })

  it("pulls the newest versions first, then the older pages", async() => {
    const { server } = await withVersions(5)
    const b = device(server)
    b.client.historyPages = 1
    expect(await b.engine.run()).toBe(true)
    expect(await versionIds(b.db)).toEqual([4, 5])
    expect(await oldest(b.db)).toBe(4)

    b.client.historyPages = Infinity
    expect(await b.engine.run()).toBe(true)
    await expectSameHistory(server, b.db)
    expect(await oldest(b.db)).toBeNull()
  })

  it("gets what is new before it continues an interrupted download", async() => {
    const { server, a, id } = await withVersions(6)
    const b = device(server)
    b.client.historyPages = 1
    expect(await b.engine.run()).toBe(true)
    for (const text of ["6", "7", "8"]) {
      await editNote(a.db, id, { text })
      expect(await a.engine.run()).toBe(true)
    }

    // Two pages of new versions, then one of the older ones
    b.client.historyPages = 2
    expect(await b.engine.run()).toBe(true)
    expect(await versionIds(b.db)).toEqual([5, 6, 7, 8, 9])
    b.client.historyPages = 2
    expect(await b.engine.run()).toBe(true)
    expect(await versionIds(b.db)).toEqual([3, 4, 5, 6, 7, 8, 9])

    b.client.historyPages = Infinity
    expect(await b.engine.run()).toBe(true)
    await expectSameHistory(server, b.db)
  })

  it("drops the versions that the server cleaned up, also while older ones are still missing", async() => {
    const { server, a, id } = await withVersions(8)
    const b = device(server)
    b.client.historyPages = 2
    expect(await b.engine.run()).toBe(true)
    expect(await oldest(b.db)).toBe(5)

    server.trimHistory(3)
    b.client.historyPages = Infinity
    for (const { db, engine } of [a, b]) {
      expect(await engine.syncNow()).toBe(true)
      expect(await versionIds(db)).toEqual([6, 7, 8])
      await expectSameHistory(server, db)
    }

    // The oldest change still has what was there before it
    expect((await texts(b.db))[0]).toEqual(["4", "5"])

    // A deleted note is gone for good once nothing mentions it
    await removeNote(a.db, id)
    expect(await a.engine.run()).toBe(true)
    server.purge()
    expect(server.notes.has(id)).toBe(true)
    await addNote(a.db, { type: "Text", text: "other" })
    expect(await a.engine.run()).toBe(true)
    server.trimHistory(1)
    server.purge()
    expect(server.notes.has(id)).toBe(false)
    expect(await a.engine.syncNow()).toBe(true)
    await expectSameHistory(server, a.db)
  })

  it("replaces the copy on a full pull", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const group = await addGroup(a.db, "Work")
    await addNote(a.db, { type: "Text", text: "1", groupId: group })
    expect(await a.engine.run()).toBe(true)
    await a.db.versions.put({ ...(await a.db.versions.toArray())[0]!, id: 99 })
    await a.db.versionNotes.put({ ...(await a.db.versionNotes.toArray())[0]!, id: 99 })
    await a.db.versionGroups.put({ ...(await a.db.versionGroups.toArray())[0]!, id: 99 })

    // A cursor ahead of the server: the database was restored
    await a.db.meta.put({ key: MetaKeys.historyCursor, value: 50 })
    expect(await a.engine.syncNow()).toBe(true)
    await expectSameHistory(server, a.db)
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

    const deleted = (await a.db.versionNotes.toArray()).find(change => change.kind === "Deleted")
    const revision = deleted?.revision ?? 0
    expect(await restoreNote(a.db, id, revision, { groupId: null, type: "Text", title: "T", text: "content", items: null, sortKey: "a", pinned: false })).toBe(true)
    expect(await restoreNote(a.db, id, revision, { groupId: null, type: "Text", title: "T", text: "content", items: null, sortKey: "a", pinned: false })).toBe(false)
    expect(await a.engine.run()).toBe(true)
    expect(await b.engine.run()).toBe(true)

    expect(await b.db.notes.get(id)).toMatchObject({ deleted: false, text: "content", dirty: 0 })
    expect(await a.db.notes.get(id)).toMatchObject({ deleted: false, dirty: 0 })
    expect((await b.db.versionNotes.toArray()).map(change => change.kind)).toEqual(synced ? ["Created", "Deleted", "Restored"] : ["Created"])
  })

  it.each([
    { name: "after the delete synced", synced: true },
    { name: "before the delete synced", synced: false }
  ])("restores a deleted group with its notes $name", async({ synced }) => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const group = await addGroup(a.db, "Work")
    const other = await addGroup(a.db, "Home")
    const stays = await addNote(a.db, { type: "Text", title: "Stays", groupId: group })
    const moved = await addNote(a.db, { type: "Text", title: "Moved", groupId: group })
    const gone = await addNote(a.db, { type: "Text", title: "Gone", groupId: group })
    const loose = await addNote(a.db, { type: "Text", title: "Loose" })
    expect(await a.engine.run()).toBe(true)
    const { sortKey } = (await a.db.groups.get(group))!

    await removeGroup(a.db, group)
    expect((await a.db.groups.get(group))!.removedNoteIds!.toSorted()).toEqual([stays, moved, gone].toSorted())
    let revision = 0
    if (synced) {
      expect(await a.engine.run()).toBe(true)
      expect(await a.db.groups.get(group)).toBeUndefined()
      const deleted = (await a.db.versionGroups.where("groupId").equals(group).toArray()).find(change => change.kind === "Deleted")!
      expect(deleted.before).toMatchObject({ name: "Work" })
      expect((await a.db.versionNotes.where("versionId").equals(deleted.versionId).toArray()).map(change => change.noteId).toSorted()).toEqual([stays, moved, gone].toSorted())
      revision = deleted.revision
    }

    await editNote(a.db, moved, { groupId: other })
    await removeNote(a.db, gone)
    const fields = { name: "Work", sortKey, hiddenFromHome: false }
    expect(await restoreGroup(a.db, group, revision, fields, [stays, moved, gone, "missing"])).toBe(true)
    expect(await restoreGroup(a.db, group, revision, fields, [loose])).toBe(false)
    expect((await a.db.groups.get(group))!.removedNoteIds).toBeUndefined()
    expect(await a.engine.run()).toBe(true)
    expect(await b.engine.run()).toBe(true)

    for (const { db } of [a, b]) {
      expect(await db.groups.get(group)).toMatchObject({ deleted: false, name: "Work", sortKey, dirty: 0 })
      expect(await db.notes.get(stays)).toMatchObject({ groupId: group, dirty: 0 })
      expect(await db.notes.get(moved)).toMatchObject({ groupId: other, dirty: 0 })
      expect(await db.notes.get(gone)).toBeUndefined()
      expect(await db.notes.get(loose)).toMatchObject({ groupId: null })
      await expectSameHistory(server, db)
    }

    const kinds = (await b.db.versionGroups.where("groupId").equals(group).toArray()).map(change => change.kind)
    expect(kinds).toEqual(synced ? ["Created", "Deleted", "Restored"] : ["Created"])
  })

  it("keeps syncing notes when the history fails", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    a.client.historyOffline = true
    const id = await addNote(a.db, { type: "Text", text: "1" })

    expect(await a.engine.run()).toBe(true)
    expect(await a.db.versions.count()).toBe(0)
    expect(await b.engine.run()).toBe(true)
    expect(await b.db.notes.get(id)).toMatchObject({ text: "1" })

    a.client.historyOffline = false
    expect(await a.engine.run()).toBe(true)
    await expectSameHistory(server, a.db)
  })
})
