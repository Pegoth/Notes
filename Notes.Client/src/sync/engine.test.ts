import Dexie from "dexie"
import { v7 as uuidv7 } from "uuid"
import { afterEach, describe, expect, it, vi } from "vitest"
import { addDashboard, addGroup, addNote, editDashboard, editNote, MetaKeys, type NoteRecord, NotesDatabase, removeDashboard, removeGroup, removeNote, restoreNote } from "@/db/database.ts"
import { ApiError } from "@/services/apiError.ts"
import { FakeSyncClient, FakeSyncServer } from "@/test/fakeSyncServer.ts"
import { SyncEngine, type SyncEngineState } from "./engine.ts"
import { compareByKey, keyBetween } from "./keys.ts"

// fake-indexeddb is loaded by the vitest setup (vite.config.mts)

interface Device {
  db: NotesDatabase
  client: FakeSyncClient
  engine: SyncEngine
  states: SyncEngineState[]
}

const devices: Device[] = []

function device(server: FakeSyncServer): Device {
  const db = new NotesDatabase(`test-${uuidv7()}`)
  const client = new FakeSyncClient(server)
  const states: SyncEngineState[] = []
  const engine = new SyncEngine({ db, api: client, lockName: db.name, conflictSuffix: () => " (conflict copy)", onState: state => states.push(state) })
  const created = { db, client, engine, states }
  devices.push(created)
  return created
}

// The live notes in display order
async function live(db: NotesDatabase) {
  return (await db.notes.filter(note => !note.deleted).toArray()).toSorted(compareByKey)
}

// A text note that both devices have synced
async function sharedNote(a: Device, b: Device, text = "a\nb\nc") {
  const id = await addNote(a.db, { type: "Text", title: "T", text })
  expect(await a.engine.run()).toBe(true)
  expect(await b.engine.run()).toBe(true)
  return id
}

afterEach(async() => {
  for (const { db, engine } of devices.splice(0)) {
    await engine.dispose()
    db.close()
    await Dexie.delete(db.name)
  }
})

describe("SyncEngine", () => {
  it("syncs a new note to another device", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)

    const id = await sharedNote(a, b, "World")

    expect(await b.db.notes.get(id)).toMatchObject({ title: "T", text: "World", dirty: 0, serverRevision: 1, base: { title: "T", text: "World" } })
    expect(await a.db.notes.get(id)).toMatchObject({ dirty: 0, sent: null, serverRevision: 1 })
    expect(await b.db.meta.get(MetaKeys.cursor)).toMatchObject({ value: 1 })
    expect(a.states.map(state => state.status)).toEqual(["syncing", "idle"])
  })

  it("treats a lost response as applied when the change is sent again", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const id = await sharedNote(a, device(server))

    await editNote(a.db, id, { title: "Changed" })
    a.client.loseNextResponse = true
    expect(await a.engine.run()).toBe(false)
    expect(a.states.at(-1)).toEqual({ status: "offline", errorCode: undefined })
    expect(server.notes.get(id)!.title).toBe("Changed")
    expect(await a.db.notes.get(id)).toMatchObject({ dirty: 1, sent: { payload: { title: "Changed" } } })

    // The server answers Conflict, because the base is outdated, but with the sent fields
    expect(await a.engine.syncNow()).toBe(true)
    const notes = await a.db.notes.toArray()
    expect(notes).toHaveLength(1)
    expect(notes[0]).toMatchObject({ title: "Changed", dirty: 0, sent: null, serverRevision: server.notes.get(id)!.revision })
  })

  it("keeps an edit made after a lost response without a conflict copy", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const id = await sharedNote(a, device(server))

    await editNote(a.db, id, { text: "1\nb\nc" })
    a.client.loseNextResponse = true
    expect(await a.engine.run()).toBe(false)

    await editNote(a.db, id, { text: "2\nb\nc" })
    expect(await a.engine.syncNow()).toBe(true)

    expect(await a.db.notes.count()).toBe(1)
    expect(await a.db.notes.get(id)).toMatchObject({ text: "2\nb\nc", dirty: 0 })
    expect(server.notes.get(id)!.text).toBe("2\nb\nc")
  })

  it("pushes an edit made while a push is in flight", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const id = await sharedNote(a, device(server))

    await editNote(a.db, id, { text: "y" })
    a.client.afterPush = async() => {
      a.client.afterPush = undefined
      await editNote(a.db, id, { title: "During" })
    }

    expect(await a.engine.run()).toBe(true)
    expect(server.notes.get(id)).toMatchObject({ title: "During", text: "y" })
    expect(await a.db.notes.get(id)).toMatchObject({ title: "During", text: "y", dirty: 0 })
  })

  it("stops merging a record after three attempts in one run", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const id = await sharedNote(a, device(server))
    const before = server.pushes.length

    await editNote(a.db, id, { text: "edited" })
    a.client.afterPush = () => editNote(a.db, id, note => ({ title: `${note.title}!` }))
    expect(await a.engine.run()).toBe(true)
    expect(server.pushes.length - before).toBe(4)
    expect(await a.db.notes.get(id)).toMatchObject({ dirty: 1 })

    a.client.afterPush = undefined
    expect(await a.engine.run()).toBe(true)
    expect(await a.db.notes.get(id)).toMatchObject({ title: "T!!!!", dirty: 0 })
  })

  it("merges concurrent edits of different lines", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)

    await editNote(a.db, id, { text: "A\nb\nc" })
    await editNote(b.db, id, { text: "a\nb\nC", title: "B" })
    await a.engine.run()
    await b.engine.run()
    await a.engine.run()

    for (const { db } of [a, b]) {
      expect(await db.notes.toArray()).toMatchObject([{ id, title: "B", text: "A\nb\nC", dirty: 0 }])
    }

    expect(server.notes.get(id)).toMatchObject({ title: "B", text: "A\nb\nC" })
  })

  it("keeps both versions in a conflict copy when edits can't be merged", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)

    await editNote(a.db, id, { text: "a\nX\nc" })
    await editNote(b.db, id, { text: "a\nY\nc" })
    await a.engine.run()
    await b.engine.run()
    await a.engine.run()

    const notes = await live(b.db)
    expect(notes.map(note => [note.title, note.text])).toEqual([["T", "a\nX\nc"], ["T (conflict copy)", "a\nY\nc"]])
    expect(notes[0]!.id).toBe(id)
    expect(notes.every(note => note.dirty === 0)).toBe(true)
    expect((await live(a.db)).map(note => [note.id, note.sortKey])).toEqual(notes.map(note => [note.id, note.sortKey]))
  })

  it("finishes a delete made on both sides without pushing it again", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)

    await removeNote(a.db, id)
    await removeNote(b.db, id)
    await a.engine.run()
    await b.engine.run()

    expect(await b.db.notes.get(id)).toBeUndefined()
    expect(await a.db.notes.get(id)).toBeUndefined()
    // The create, a's delete and b's delete (a Conflict with the tombstone)
    expect(server.pushes.filter(push => push.notes.some(note => note.id === id))).toHaveLength(3)
  })

  it("lets an edit beat a delete", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)

    await removeNote(a.db, id)
    await editNote(b.db, id, { title: "Edited" })
    await a.engine.run()
    await b.engine.run()
    await a.engine.run()

    expect(server.notes.get(id)).toMatchObject({ deleted: false, title: "Edited", text: "a\nb\nc" })
    expect(await a.db.notes.get(id)).toMatchObject({ deleted: false, title: "Edited", dirty: 0 })
  })

  it("doesn't push a rejected change again until the next local edit", async() => {
    const server = new FakeSyncServer()
    server.rejectNote = change => change.title.length > 5 ? "Invalid" : undefined
    const a = device(server)

    const id = await addNote(a.db, { type: "Text", title: "Too long" })
    expect(await a.engine.run()).toBe(true)
    expect(await a.db.notes.get(id)).toMatchObject({ syncError: "Invalid", dirty: 1, sent: null })

    const pushes = server.pushes.length
    expect(await a.engine.run()).toBe(true)
    expect(server.pushes).toHaveLength(pushes)

    await editNote(a.db, id, { title: "Short" })
    expect(await a.engine.run()).toBe(true)
    expect(await a.db.notes.get(id)).toMatchObject({ syncError: null, dirty: 0 })
    expect(server.notes.get(id)!.title).toBe("Short")
  })

  it("drops what the server no longer has on a full pull, but keeps unsynced records", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const kept = await sharedNote(a, b)
    const purged = await sharedNote(a, b)

    await removeNote(a.db, purged)
    await a.engine.run()
    // Only a note without versions is purged
    server.versions = []
    server.versionNotes = []
    server.versionGroups = []
    server.purge()
    expect(server.pull(Number((await b.db.meta.get(MetaKeys.cursor))!.value)).full).toBe(true)

    server.rejectNote = change => change.title === "Unsynced" ? "Invalid" : undefined
    const unsynced = await addNote(b.db, { type: "Text", title: "Unsynced" })
    expect(await b.engine.run()).toBe(true)

    expect((await b.db.notes.toArray()).map(note => note.id).toSorted()).toEqual([kept, unsynced].toSorted())
    expect(await b.db.notes.get(unsynced)).toMatchObject({ dirty: 1, syncError: "Invalid" })
    expect(await b.db.meta.get(MetaKeys.cursor)).toMatchObject({ value: server.revision })
  })

  it("converges when two devices add a note at the same place", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    await sharedNote(a, b)

    const fromA = await addNote(a.db, { type: "Text", title: "A" })
    const fromB = await addNote(b.db, { type: "Text", title: "B" })
    expect((await a.db.notes.get(fromA))!.sortKey).toBe((await b.db.notes.get(fromB))!.sortKey)

    await a.engine.run()
    await b.engine.run()
    await a.engine.run()

    const order = async(db: NotesDatabase) => (await live(db)).map(note => [note.id, note.sortKey, note.dirty])
    const onA = await order(a.db)
    expect(onA).toEqual(await order(b.db))
    expect(new Set(onA.map(([, key]) => key)).size).toBe(3)
    expect(onA.every(([id, key, dirty]) => dirty === 0 && server.notes.get(id as string)!.sortKey === key)).toBe(true)
  })

  it("syncs when the server announces another revision, but not for its own changes", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)

    // b is there already
    b.client.pulls = 0
    await b.engine.announce(server.revision)
    expect(b.client.pulls).toBe(0)

    await editNote(a.db, id, { title: "Remote" })
    await a.engine.run()
    await b.engine.announce(server.revision)
    expect(await b.db.notes.get(id)).toMatchObject({ title: "Remote" })
    expect(b.client.pulls).toBe(1)

    // The server tells everyone, also the device that made the change, and maybe before its run is over
    a.client.pulls = 0
    await editNote(a.db, id, { title: "Own" })
    let announced: Promise<void> | undefined
    a.client.afterPush = async() => {
      announced = a.engine.announce(server.revision)
    }
    await a.engine.run()
    await announced
    expect(a.client.pulls).toBe(1)

    // Many at once need one run
    await Promise.all([b.engine.announce(server.revision - 1), b.engine.announce(server.revision), b.engine.announce(server.revision)])
    expect(await b.db.notes.get(id)).toMatchObject({ title: "Own" })
    expect(b.client.pulls).toBe(2)
  })

  it("follows an announcement of a restored database, and one that comes while it waits to retry", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)

    // Behind the cursor
    server.revision = 0
    a.client.pulls = 0
    await a.engine.announce(0)
    expect(a.client.pulls).toBe(1)

    // The last run failed, so there may be something to send, whatever the revision is
    await editNote(a.db, id, { title: "Local" })
    a.client.offline = true
    expect(await a.engine.run()).toBe(false)
    a.client.offline = false
    await a.engine.announce(0)
    expect(server.notes.get(id)!.title).toBe("Local")
    expect(a.states.at(-1)).toEqual({ status: "idle" })

    a.engine.stop()
    a.client.pulls = 0
    await a.engine.announce(999)
    expect(a.client.pulls).toBe(0)
  })

  it("sends an edit after the server's pause", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const wait = vi.spyOn(globalThis, "setTimeout")
    const pauses = () => wait.mock.calls.map(([, delay]) => delay).filter(delay => delay === 1500 || delay === 700)

    try {
      a.engine.schedule()
      server.sendAfterMilliseconds = 700
      await a.engine.run()
      a.engine.schedule()
      expect(pauses()).toEqual([1500, 700])
    } finally {
      wait.mockRestore()
    }
  })

  it("merges server changes into a note open in the editor", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)
    a.engine.hold(id)

    await editNote(b.db, id, { title: "Remote" })
    await b.engine.run()
    await a.engine.run()
    expect(await a.db.notes.get(id)).toMatchObject({ title: "Remote", dirty: 0, pendingServer: null })

    // Both edited, in different lines
    await editNote(a.db, id, { text: "a!\nb\nc" })
    await editNote(b.db, id, { text: "a\nb\nc!" })
    await b.engine.run()
    await a.engine.run()
    expect(await a.db.notes.get(id)).toMatchObject({ text: "a!\nb\nc!", dirty: 0, pendingServer: null })
    expect(server.notes.get(id)!.text).toBe("a!\nb\nc!")

    // Deleted elsewhere: the editor sees it go
    await b.engine.run()
    await removeNote(b.db, id)
    await b.engine.run()
    await a.engine.run()
    expect(await a.db.notes.get(id)).toBeUndefined()
  })

  it("keeps a server version that would need a conflict copy until the editor closes", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)
    a.engine.hold(id)

    await editNote(a.db, id, { text: "a\nlocal\nc" })
    await editNote(b.db, id, { text: "a\nremote\nc" })
    await b.engine.run()
    await a.engine.run()
    expect(await a.db.notes.get(id)).toMatchObject({ text: "a\nlocal\nc", dirty: 1, pendingServer: { text: "a\nremote\nc" } })

    // Edits while it waits aren't sent
    await editNote(a.db, id, { text: "a\nlocal!\nc" })
    await a.engine.run()
    expect(server.notes.get(id)!.text).toBe("a\nremote\nc")
    expect(server.notes.size).toBe(1)

    // A newer server version that fits takes its place
    await editNote(b.db, id, { text: "a\nb\nc", title: "Back" })
    await b.engine.run()
    await a.engine.run()
    expect(server.notes.get(id)).toMatchObject({ title: "Back", text: "a\nlocal!\nc" })
    expect(await a.db.notes.get(id)).toMatchObject({ dirty: 0, pendingServer: null })

    // Otherwise closing the editor makes the copy
    await editNote(a.db, id, { text: "a\nmine\nc" })
    await b.engine.run()
    await editNote(b.db, id, { text: "a\ntheirs\nc" })
    await b.engine.run()
    await a.engine.run()
    expect(await live(a.db)).toHaveLength(1)
    await a.engine.release(id)
    expect((await live(a.db)).map(note => [note.title, note.text])).toEqual([["Back", "a\ntheirs\nc"], ["Back (conflict copy)", "a\nmine\nc"]])

    await a.engine.run()
    expect(server.notes.size).toBe(2)
  })

  it("drops an open note that a full pull no longer has", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const id = await sharedNote(a, b)
    a.engine.hold(id)

    server.notes.delete(id)
    server.revision = 0
    await a.engine.run()
    expect(await a.db.notes.get(id)).toBeUndefined()
  })

  it("moves the notes of a deleted group out of it", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const groupId = await addGroup(a.db, "G")
    const id = await addNote(a.db, { type: "Text", title: "T", groupId })
    await a.engine.run()
    await b.engine.run()
    expect(await b.db.notes.get(id)).toMatchObject({ groupId })

    await removeGroup(a.db, groupId)
    expect(await a.db.notes.get(id)).toMatchObject({ groupId: null, dirty: 0, base: { groupId: null } })

    await a.engine.run()
    await b.engine.run()
    expect(server.notes.get(id)!.groupId).toBeNull()
    expect(server.groups.get(groupId)!.deleted).toBe(true)
    for (const { db } of [a, b]) {
      expect(await db.groups.count()).toBe(0)
      expect(await db.notes.get(id)).toMatchObject({ groupId: null, dirty: 0 })
    }
  })

  it("pushes in batches of at most 200 changes", async() => {
    const server = new FakeSyncServer()
    const a = device(server)

    let sortKey: string | null = null
    for (let i = 0; i < 450; i++) {
      sortKey = keyBetween(sortKey, null)
      await addNote(a.db, { type: "Text", title: `${i}`, sortKey })
    }

    expect(await a.engine.run()).toBe(true)
    expect(server.pushes.map(push => push.notes.length)).toEqual([200, 200, 50])
    expect(await a.db.notes.where("dirty").equals(1).count()).toBe(0)
  })

  it("reports offline on a network error and an error status otherwise", async() => {
    const server = new FakeSyncServer()
    const a = device(server)

    a.client.offline = true
    expect(await a.engine.run()).toBe(false)
    expect(a.states.at(-1)).toEqual({ status: "offline", errorCode: undefined })

    a.client.offline = false
    a.client.pull = () => Promise.reject(new ApiError("Server error", 500, "Unknown"))
    expect(await a.engine.syncNow()).toBe(false)
    expect(a.states.at(-1)).toEqual({ status: "error", errorCode: "Unknown" })
  })

  it("converges when two devices add a group at the same place", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)

    const fromA = await addGroup(a.db, "A")
    const fromB = await addGroup(b.db, "B")
    expect((await a.db.groups.get(fromA))!.sortKey).toBe((await b.db.groups.get(fromB))!.sortKey)

    await a.engine.run()
    await b.engine.run()
    await a.engine.run()

    const order = async(db: NotesDatabase) => (await db.groups.toArray()).toSorted(compareByKey).map(group => [group.id, group.sortKey, group.dirty])
    const onA = await order(a.db)
    expect(onA).toEqual(await order(b.db))
    expect(new Set(onA.map(([, key]) => key)).size).toBe(2)
    expect(onA.every(([id, key, dirty]) => dirty === 0 && server.groups.get(id as string)!.sortKey === key)).toBe(true)
  })

  it("repairs a tie among pinned notes but not a key shared across the sections", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const pinned = await addNote(a.db, { type: "Text", title: "Pinned", pinned: true, sortKey: "a0" })
    const tied = await addNote(a.db, { type: "Text", title: "Tied", pinned: true, sortKey: "a0" })
    const other = await addNote(a.db, { type: "Text", title: "Other", pinned: false, sortKey: "a0" })
    const otherVersion = (await a.db.notes.get(other))!.localVersion
    await a.engine.run()
    await a.engine.run()

    const keys = await Promise.all([pinned, tied, other].map(async id => (await a.db.notes.get(id))!))
    expect(new Set(keys.slice(0, 2).map(note => note.sortKey)).size).toBe(2)
    expect(keys[2]).toMatchObject({ sortKey: "a0", localVersion: otherVersion })
    expect(keys.every(note => note.dirty === 0 && server.notes.get(note.id)!.sortKey === note.sortKey)).toBe(true)
  })

  it("keeps a conflict copy of a pinned note among the pinned notes", async() => {
    const server = new FakeSyncServer()
    const a = device(server)
    const b = device(server)
    const first = await addNote(a.db, { type: "Text", title: "T", text: "a\nb\nc", pinned: true, sortKey: "a0" })
    const other = await addNote(a.db, { type: "Text", title: "Other", pinned: false, sortKey: "a1" })
    const last = await addNote(a.db, { type: "Text", title: "Last", pinned: true, sortKey: "a2" })
    await a.engine.run()
    await b.engine.run()

    await editNote(a.db, first, { text: "a\nX\nc" })
    await editNote(b.db, first, { text: "a\nY\nc" })
    await a.engine.run()
    await b.engine.run()

    const shown = (await live(b.db)).toSorted((x: NoteRecord, y: NoteRecord) => Number(y.pinned) - Number(x.pinned) || compareByKey(x, y))
    const copy = shown[1]!
    expect(shown.map(note => note.id)).toEqual([first, copy.id, last, other])
    expect(copy).toMatchObject({ title: "T (conflict copy)", pinned: true })
  })

  describe("shared notes", () => {
    const sharedBy = { userName: "anna", canEdit: true, ended: false }
    const readOnly = { ...sharedBy, canEdit: false }

    // A note that another user shared with this one, on both of their devices
    async function received(a: Device, b: Device, server: FakeSyncServer) {
      const id = await sharedNote(a, b)
      server.changeByOther(id, { sharedBy })
      await a.engine.run()
      await b.engine.run()
      return id
    }

    it("takes over how a note is shared, without touching local changes", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const b = device(server)
      const id = await sharedNote(a, b)
      expect(await a.db.notes.get(id)).toMatchObject({ sharedBy: null, sharing: null })

      server.changeByOther(id, { sharing: "People" })
      await editNote(a.db, id, { text: "a!\nb\nc" })
      await a.engine.run()
      await b.engine.run()
      expect(await a.db.notes.get(id)).toMatchObject({ sharing: "People", text: "a!\nb\nc", dirty: 0 })
      expect(await b.db.notes.get(id)).toMatchObject({ sharing: "People", text: "a!\nb\nc", dirty: 0 })

      server.changeByOther(id, { sharing: null })
      await a.engine.run()
      expect(await a.db.notes.get(id)).toMatchObject({ sharing: null, dirty: 0 })
      // Never sent back
      expect(server.pushes.flatMap(push => push.notes).some(note => "sharing" in note || "sharedBy" in note)).toBe(false)
    })

    it("learns it from a full pull for the notes it has already", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const id = await received(a, device(server), server)
      const revision = server.revision

      // As after the update of the local database, once with a local change
      for (const dirty of [0, 1] as const) {
        await a.db.notes.update(id, { sharedBy: null, dirty: 0 })
        if (dirty) {
          await editNote(a.db, id, { pinned: true })
          a.client.offline = true
        }
        await a.db.meta.delete(MetaKeys.cursor)
        await a.engine.run()
        a.client.offline = false
        await a.engine.run()
        expect(await a.db.notes.get(id)).toMatchObject({ sharedBy, dirty: 0 })
      }
      expect(server.revision).toBe(revision + 1)
    })

    it("keeps unsent text in a copy of the user's own when the note became read-only", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const id = await received(a, device(server), server)

      // Open in the editor: nobody can go on typing in it, so it doesn't wait
      a.engine.hold(id)
      await editNote(a.db, id, { text: "a\nb\nmine", pinned: true })
      server.changeByOther(id, { sharedBy: readOnly, title: "Theirs" })
      await a.engine.run()

      const notes = await live(a.db)
      expect(notes.map(note => [note.title, note.text, note.sharedBy, note.pinned])).toEqual([
        ["Theirs", "a\nb\nc", readOnly, true],
        ["T (conflict copy)", "a\nb\nmine", null, true]
      ])
      expect(notes.every(note => note.dirty === 0)).toBe(true)
      expect(server.notes.get(id)).toMatchObject({ title: "Theirs", text: "a\nb\nc", pinned: true })
      expect(server.notes.size).toBe(2)
    })

    it("moves, pins and collapses a read-only note, but never sends its content", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const list = [{ id: uuidv7(), text: "x", checked: false, collapsed: false, children: [{ id: uuidv7(), text: "y", checked: false, collapsed: false, children: [] }] }]
      const id = await addNote(a.db, { type: "Checklist", items: list })
      await a.engine.run()
      server.changeByOther(id, { sharedBy: readOnly })
      await a.engine.run()

      expect(await editNote(a.db, id, { title: "Mine" })).toBe(false)
      expect(await editNote(a.db, id, { items: [{ ...list[0]!, checked: true }], pinned: true })).toBe(false)
      expect(await a.db.notes.get(id)).toMatchObject({ title: "", pinned: false, dirty: 0 })

      expect(await editNote(a.db, id, { items: [{ ...list[0]!, collapsed: true }], pinned: true })).toBe(true)
      await a.engine.run()
      expect(server.notes.get(id)).toMatchObject({ pinned: true, items: [{ text: "x", collapsed: true }] })
      expect(await live(a.db)).toMatchObject([{ id, pinned: true, dirty: 0 }])
    })

    it("deletes the note even when another user goes on typing", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const b = device(server)
      const id = await received(a, b, server)

      await removeNote(a.db, id)
      await editNote(b.db, id, { pinned: true })
      server.changeByOther(id, { text: "typing" })
      await a.engine.run()
      expect(server.notes.get(id)).toMatchObject({ deleted: true })
      expect(await a.db.notes.get(id)).toBeUndefined()

      // Pinned on another device meanwhile: that doesn't bring it back
      await b.engine.run()
      expect(await b.db.notes.get(id)).toBeUndefined()
      expect(server.notes.get(id)).toMatchObject({ deleted: true })
    })

    it("brings back a note whose delete the server has applied without an answer, as the user's own", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const id = await received(a, device(server), server)
      const fields = (await a.db.notes.get(id))!

      a.client.loseNextResponse = true
      await removeNote(a.db, id)
      await a.engine.run()
      expect(server.notes.get(id)!.deleted).toBe(true)
      expect(await restoreNote(a.db, id, 0, { groupId: null, type: "Text", title: fields.title, text: fields.text, items: null, sortKey: fields.sortKey, pinned: false })).toBe(true)
      await a.engine.run()

      expect(server.notes.get(id)).toMatchObject({ deleted: false, text: "a\nb\nc" })
      expect(await live(a.db)).toMatchObject([{ id, text: "a\nb\nc", sharedBy: null, dirty: 0 }])
    })
  })

  describe("dashboards", () => {
    const tile = (noteId: string, x: number, y = 0) => ({ page: null, noteId, inDrawer: false, x, y, width: 1, height: 1 })

    // A dashboard with two notes that both devices have synced
    async function sharedDashboard(a: Device, b: Device) {
      const first = await addNote(a.db, { type: "Text", title: "1" })
      const second = await addNote(a.db, { type: "Text", title: "2" })
      const id = await addDashboard(a.db, { name: "Desk", columns: 4, rows: 3 })
      await editDashboard(a.db, id, { items: [tile(first, 0), tile(second, 1)] })
      expect(await a.engine.run()).toBe(true)
      expect(await b.engine.run()).toBe(true)
      return { id, first, second }
    }

    it("syncs a dashboard and its layout to another device, after the notes it names", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const b = device(server)

      const { id, first, second } = await sharedDashboard(a, b)

      expect(server.pushes[0]!.dashboards).toHaveLength(1)
      expect(await b.db.dashboards.get(id)).toMatchObject({ name: "Desk", columns: 4, rows: 3, dirty: 0, serverRevision: 1 })
      expect((await b.db.dashboards.get(id))!.items).toEqual([tile(first, 0), tile(second, 1)])
    })

    it("merges layouts arranged offline on two devices", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const b = device(server)
      const { id, first, second } = await sharedDashboard(a, b)

      await editDashboard(a.db, id, dashboard => ({ items: dashboard.items.map(item => item.noteId === first ? tile(first, 3) : item) }))
      await editDashboard(b.db, id, dashboard => ({ name: "Work", items: dashboard.items.map(item => item.noteId === second ? tile(second, 1, 2) : item) }))
      expect(await a.engine.run()).toBe(true)
      expect(await b.engine.run()).toBe(true)
      expect(await a.engine.run()).toBe(true)

      for (const db of [a.db, b.db]) {
        const dashboard = (await db.dashboards.get(id))!
        expect(dashboard).toMatchObject({ name: "Work", dirty: 0 })
        expect(dashboard.items.toSorted((x, y) => x.x - y.x)).toEqual([tile(second, 1, 2), tile(first, 3)])
      }
    })

    it("finishes a dashboard deleted on both sides without pushing it again", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const b = device(server)
      const { id } = await sharedDashboard(a, b)

      await removeDashboard(a.db, id)
      await removeDashboard(b.db, id)
      expect(await a.engine.run()).toBe(true)
      expect(await b.engine.run()).toBe(true)

      // Confirmed tombstones are dropped
      expect(await a.db.dashboards.get(id)).toBeUndefined()
      expect(await b.db.dashboards.get(id)).toBeUndefined()
      expect(server.pushes.filter(push => push.dashboards.length > 0)).toHaveLength(3)
    })

    it("drops a dashboard the server no longer has on a full pull", async() => {
      const server = new FakeSyncServer()
      const a = device(server)
      const b = device(server)
      const { id } = await sharedDashboard(a, b)

      server.dashboards.delete(id)
      await b.db.meta.delete(MetaKeys.cursor)
      expect(await b.engine.run()).toBe(true)
      expect(await b.db.dashboards.get(id)).toBeUndefined()
    })
  })
})
