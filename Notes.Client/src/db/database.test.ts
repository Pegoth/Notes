import Dexie from "dexie"
import { v7 as uuidv7 } from "uuid"
import { afterEach, describe, expect, it } from "vitest"
import { compareByKey } from "@/sync/keys.ts"
import { addDashboard, addGroup, addNote, editDashboard, editGroup, MetaKeys, NotesDatabase, removeDashboard } from "./database.ts"

// fake-indexeddb is loaded by the vitest setup (vite.config.mts)

const names: string[] = []

function databaseName() {
  const name = `test-${uuidv7()}`
  names.push(name)
  return name
}

afterEach(async() => {
  for (const name of names.splice(0)) {
    await Dexie.delete(name)
  }
})

describe("NotesDatabase", () => {
  it("fills in the 1.1 fields when it upgrades a 1.0 database, and pulls everything again", async() => {
    const name = databaseName()
    const old = new Dexie(name)
    old.version(1).stores({ notes: "id, dirty, groupId", groups: "id, dirty", meta: "key" })
    const sync = { createdAt: "", updatedAt: "", dirty: 0, localVersion: 1, serverRevision: 1, sent: null, pendingServer: null, syncError: null }
    const noteFields = { deleted: false, groupId: null, type: "Text", title: "T", text: "x", items: null, sortKey: "a0" }
    await old.table("notes").add({ id: "n", ...noteFields, ...sync, base: noteFields, sent: { localVersion: 1, payload: { id: "n", ...noteFields }, unconfirmed: [] } })
    await old.table("groups").bulkAdd([
      { id: "g1", deleted: false, name: "beta", ...sync, base: { deleted: false, name: "beta" } },
      { id: "g2", deleted: false, name: "Álmok", ...sync, base: { deleted: false, name: "Álmok" } },
      { id: "g3", deleted: false, name: "alpha", ...sync, base: null }
    ])
    await old.table("meta").bulkAdd([{ key: MetaKeys.cursor, value: 5 }, { key: MetaKeys.lastSyncAt, value: "then" }])
    old.close()

    const db = new NotesDatabase(name)
    const note = await db.notes.get("n")
    expect(note).toMatchObject({ pinned: false, base: { pinned: false }, sent: { payload: { pinned: false } } })

    const groups = (await db.groups.toArray()).toSorted(compareByKey)
    expect(groups.map(group => [group.name, group.sortKey, group.hiddenFromHome])).toEqual([["Álmok", "a0", false], ["alpha", "a1", false], ["beta", "a2", false]])
    expect(groups.map(group => group.base?.sortKey)).toEqual(["a0", undefined, "a2"])
    expect(await db.meta.get(MetaKeys.cursor)).toBeUndefined()
    expect(await db.meta.get(MetaKeys.lastSyncAt)).toMatchObject({ value: "then" })
    db.close()
  })

  it("drops the history copy of 1.10, to download it again", async() => {
    const name = databaseName()
    const old = new Dexie(name)
    old.version(4).stores({ notes: "id, dirty, groupId", groups: "id, dirty", meta: "key", sliders: "[noteId+name]", history: "id, noteId, revision" })
    await old.table("history").add({ id: 1, noteId: "n", revision: 1 })
    await old.table("meta").bulkAdd([{ key: MetaKeys.cursor, value: 5 }, { key: MetaKeys.historyCursor, value: 5 }, { key: "historyMergeWithinMinutes", value: 10 }])
    old.close()

    const db = new NotesDatabase(name)
    // The cursor goes too, with the upgrade for dashboards
    expect(await db.meta.toArray()).toEqual([])
    expect(db.tables.map(table => table.name).toSorted()).toEqual(["dashboards", "groups", "meta", "notes", "sliders", "versionGroups", "versionNotes", "versions"])
    expect(await db.versions.count()).toBe(0)
    db.close()
  })

  it("adds the dashboards of 1.13 and pulls everything again, to get those an older page skipped", async() => {
    const name = databaseName()
    const old = new Dexie(name)
    old.version(5).stores({
      notes: "id, dirty, groupId",
      groups: "id, dirty",
      meta: "key",
      sliders: "[noteId+name]",
      versions: "id",
      versionNotes: "id, versionId, noteId",
      versionGroups: "id, versionId, groupId"
    })
    await old.table("meta").bulkAdd([{ key: MetaKeys.cursor, value: 5 }, { key: MetaKeys.historyCursor, value: 7 }])
    old.close()

    const db = new NotesDatabase(name)
    expect(await db.meta.toArray()).toEqual([{ key: MetaKeys.historyCursor, value: 7 }])
    expect(await db.dashboards.count()).toBe(0)
    db.close()
  })

  it("adds the sharing state of 1.18 and pulls everything again, to get it for the notes that are here", async() => {
    const name = databaseName()
    const old = new Dexie(name)
    old.version(7).stores({
      notes: "id, dirty, groupId",
      groups: "id, dirty",
      dashboards: "id, dirty",
      meta: "key",
      sliders: "[noteId+name]",
      versions: "id",
      versionNotes: "id, versionId, noteId",
      versionGroups: "id, versionId, groupId"
    })
    await old.table("notes").add({ id: "n", title: "T", dirty: 1, localVersion: 3 })
    await old.table("meta").bulkAdd([{ key: MetaKeys.cursor, value: 5 }, { key: MetaKeys.historyCursor, value: 7 }])
    old.close()

    const db = new NotesDatabase(name)
    expect(await db.meta.toArray()).toEqual([{ key: MetaKeys.historyCursor, value: 7 }])
    expect(await db.notes.toArray()).toEqual([{ id: "n", title: "T", dirty: 1, localVersion: 3, sharedBy: null, sharing: null }])
    db.close()
  })

  it("puts the stored dashboard items of 1.13 on the grid", async() => {
    const name = databaseName()
    const old = new Dexie(name)
    old.version(6).stores({
      notes: "id, dirty, groupId",
      groups: "id, dirty",
      meta: "key",
      sliders: "[noteId+name]",
      versions: "id",
      versionNotes: "id, versionId, noteId",
      versionGroups: "id, versionId, groupId",
      dashboards: "id, dirty"
    })
    const item = { page: null, noteId: "n", x: 1, y: 0, width: 1, height: 1 }
    const fields = { deleted: false, name: "Desk", sortKey: "a", columns: 4, rows: 3, items: [item] }
    await old.table("dashboards").add({
      id: "d",
      ...fields,
      dirty: 1,
      localVersion: 2,
      serverRevision: 1,
      base: { ...fields, id: "d", revision: 1, createdAt: "", updatedAt: "" },
      sent: { localVersion: 1, payload: { ...fields, id: "d", baseRevision: 1 }, unconfirmed: [] }
    })
    old.close()

    const db = new NotesDatabase(name)
    const record = await db.dashboards.get("d")
    for (const items of [record?.items, record?.base?.items, record?.sent?.payload.items]) {
      expect(items).toEqual([{ ...item, inDrawer: false }])
    }
    db.close()
  })

  it("adds a new note at the top of the unpinned notes and a new group at the end", async() => {
    const db = new NotesDatabase(databaseName())
    const pinned = await addNote(db, { type: "Text", pinned: true })
    const older = await addNote(db, { type: "Text" })
    const newer = await addNote(db, { type: "Text" })
    const unpinned = (await db.notes.filter(note => !note.pinned).toArray()).toSorted(compareByKey)
    expect(unpinned.map(note => note.id)).toEqual([newer, older])
    expect((await db.notes.get(pinned))?.pinned).toBe(true)

    const first = await addGroup(db, "B")
    const second = await addGroup(db, "A")
    expect((await db.groups.toArray()).toSorted(compareByKey).map(group => group.id)).toEqual([first, second])

    expect(await editGroup(db, first, { hiddenFromHome: true })).toBe(true)
    expect(await db.groups.get(first)).toMatchObject({ hiddenFromHome: true, dirty: 1, localVersion: 2 })
    db.close()
  })

  it("adds dashboards at the end, edits only on a change, and keeps a tombstone of a synced one", async() => {
    const db = new NotesDatabase(databaseName())
    const first = await addDashboard(db, { name: "Desk", columns: 4, rows: 3 })
    const second = await addDashboard(db, { name: "Laptop", columns: 3, rows: 2 })
    expect((await db.dashboards.toArray()).toSorted(compareByKey).map(dashboard => dashboard.id)).toEqual([first, second])
    expect(await db.dashboards.get(first)).toMatchObject({ items: [], dirty: 1, localVersion: 1 })

    const items = [{ page: null, noteId: "n", inDrawer: false, x: 1, y: 0, width: 2, height: 1 }]
    expect(await editDashboard(db, first, dashboard => ({ items: [...dashboard.items, ...items] }))).toBe(true)
    expect(await editDashboard(db, first, { items: structuredClone(items) })).toBe(true)
    expect(await db.dashboards.get(first)).toMatchObject({ items, localVersion: 2 })

    // Never synced: forgotten. Synced: a tombstone to push
    await removeDashboard(db, second)
    expect(await db.dashboards.get(second)).toBeUndefined()
    await db.dashboards.update(first, { serverRevision: 3 })
    await removeDashboard(db, first)
    expect(await db.dashboards.get(first)).toMatchObject({ deleted: true, name: "", items: [], dirty: 1 })
    expect(await editDashboard(db, first, { name: "Back" })).toBe(false)
    db.close()
  })
})
