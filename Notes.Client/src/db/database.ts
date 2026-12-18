import type { GroupChangeData, GroupData, NoteChangeData, NoteData, NoteType, NoteVersionData } from "@/models/api.ts"
import type { GroupFields, NoteFields } from "@/sync/merge.ts"
import Dexie, { type Table } from "dexie"
import { v7 as uuidv7 } from "uuid"
import { compareByKey, compareOrdinal, keyBetween } from "@/sync/keys.ts"

// #region Records
/**
 * The change last sent for a record. It is saved before the request goes out.
 */
export interface SentChange<TChange> {
  // The record's localVersion when it was sent
  localVersion: number
  payload: TChange
  // Earlier payloads whose response never arrived: the server may hold any one of them
  unconfirmed: TChange[]
}

/**
 * The sync bookkeeping kept next to the synced fields of a record.
 */
export interface SyncState<TFields, TData, TChange> {
  id: string
  // Server times once the server has the record
  createdAt: string
  updatedAt: string
  // 1 while there are local changes to push (IndexedDB can't index booleans)
  dirty: 0 | 1
  // Increased by every change of the synced fields
  localVersion: number
  // The revision of `base`; null until the server has the record
  serverRevision: number | null
  // The server's version the local fields are based on
  base: TFields | null
  sent: SentChange<TChange> | null
  // A server version that arrived while the note was open in the editor; merged when the editor closes
  pendingServer: TData | null
  // The error code the server rejected the local version with; not pushed again until the next local edit
  syncError: string | null
}

export type GroupRecord = GroupFields & SyncState<GroupFields, GroupData, GroupChangeData>
export type NoteRecord = NoteFields & SyncState<NoteFields, NoteData, NoteChangeData>

export interface MetaRecord {
  key: string
  value: unknown
}

export const MetaKeys = {
  // The sync revision of the last pull
  cursor: "cursor",
  // When the last sync finished (ISO date)
  lastSyncAt: "lastSyncAt",
  // The sync revision of the last history pull
  historyCursor: "historyCursor",
  // The server's History:MergeWithinMinutes, which the timeline groups versions by
  historyMergeWithinMinutes: "historyMergeWithinMinutes"
} as const

/**
 * The value a note's slider is set to on this device; never synced. A slider at its default value has none.
 */
export interface SliderRecord {
  noteId: string
  // The variable's name, in lower case
  name: string
  value: number
}

/**
 * A version of a note, as the server keeps it. The local copy of the history lets it be read offline.
 */
export type HistoryRecord = NoteVersionData
// #endregion

/**
 * The local data of one user.
 */
export class NotesDatabase extends Dexie {
  notes!: Table<NoteRecord, string>
  groups!: Table<GroupRecord, string>
  meta!: Table<MetaRecord, string>
  sliders!: Table<SliderRecord, [string, string]>
  history!: Table<HistoryRecord, number>

  constructor(name: string) {
    super(name)
    const stores = {
      notes: "id, dirty, groupId",
      groups: "id, dirty",
      meta: "key"
    }

    this.version(1).stores(stores)

    // Pinned notes and the manual group order (1.1): the old records get the new fields
    this.version(2).stores(stores).upgrade(async transaction => {
      await transaction.table<NoteRecord, string>("notes").toCollection().modify(note => {
        for (const fields of fieldSets(note)) {
          fields.pinned ??= false
        }
      })

      // The alphabetical order the groups had, until the next sync brings the server's keys
      const groups = transaction.table<GroupRecord, string>("groups")
      const collator = new Intl.Collator(undefined, { sensitivity: "base", numeric: true })
      let sortKey: string | null = null
      for (const group of (await groups.toArray()).toSorted((a, b) => collator.compare(a.name, b.name) || compareOrdinal(a.name, b.name) || compareOrdinal(a.id, b.id))) {
        sortKey = keyBetween(sortKey, null)
        for (const fields of fieldSets(group)) {
          fields.sortKey ??= sortKey
          fields.hiddenFromHome ??= false
        }
        await groups.put(group)
      }

      // The server didn't raise the revisions of its records, so only a full pull brings their new fields
      await transaction.table<MetaRecord, string>("meta").delete(MetaKeys.cursor)
    })

    // The values of the notes' sliders (1.6)
    this.version(3).stores({ ...stores, sliders: "[noteId+name]" })

    // The copy of the note history (1.7)
    this.version(4).stores({ ...stores, sliders: "[noteId+name]", history: "id, noteId, revision" })
  }
}

/**
 * Every set of synced fields a record holds: its own, its base, what was sent and a waiting server version. Used to fill in new fields.
 */
function fieldSets<TFields, TData, TChange>(record: TFields & SyncState<TFields, TData, TChange>): Partial<TFields & TData & TChange>[] {
  const sets: unknown[] = [record, record.base, record.sent?.payload, ...record.sent?.unconfirmed ?? [], record.pendingServer]
  return sets.filter(fields => fields !== null && fields !== undefined) as Partial<TFields & TData & TChange>[]
}

// #region Current database
let current: NotesDatabase | undefined

export function databaseName(userId: number) {
  return `notes-${userId}`
}

/**
 * Opens the user's database and makes it the current one.
 */
export function openDatabase(userId: number): NotesDatabase {
  const name = databaseName(userId)
  if (current?.name !== name) {
    current?.close()
    current = new NotesDatabase(name)
  }

  return current
}

/**
 * The signed-in user's database. Throws when no user is signed in.
 */
export function currentDatabase(): NotesDatabase {
  if (!current) {
    throw new Error("No database is open.")
  }

  return current
}

export function closeDatabase() {
  current?.close()
  current = undefined
}

/**
 * Deletes a user's local data (on logout).
 */
export async function deleteDatabase(userId: number) {
  if (current?.name === databaseName(userId)) {
    closeDatabase()
  }

  await Dexie.delete(databaseName(userId))
}

/**
 * The number of local changes the server doesn't have yet.
 */
export async function countUnsynced(db: NotesDatabase): Promise<number> {
  return await db.notes.where("dirty").equals(1).count() + await db.groups.where("dirty").equals(1).count()
}
// #endregion

// #region Local edits
// Every edit is a read-modify-write in one transaction, so it never overwrites a newer record with stale state

function newSyncState<TFields, TData, TChange>(): SyncState<TFields, TData, TChange> {
  const now = new Date().toISOString()
  return {
    id: uuidv7(),
    createdAt: now,
    updatedAt: now,
    dirty: 1,
    localVersion: 1,
    serverRevision: null,
    base: null,
    sent: null,
    pendingServer: null,
    syncError: null
  }
}

// Marks a local edit
function touch(record: SyncState<unknown, unknown, unknown>) {
  record.localVersion++
  record.dirty = 1
  record.syncError = null
  record.updatedAt = new Date().toISOString()
}

// A record the server never had and isn't being sent can simply be forgotten
function isLocalOnly(record: SyncState<unknown, unknown, unknown>) {
  return record.serverRevision === null && !record.sent
}

/**
 * Adds a note. Without a sort key it goes to the top of its part of the list (pinned or not).
 * @returns The new note's id.
 */
export async function addNote(db: NotesDatabase, values: Partial<Omit<NoteFields, "deleted">> & { type: NoteType }): Promise<string> {
  return db.transaction("rw", db.notes, async() => {
    const pinned = values.pinned ?? false
    let sortKey = values.sortKey
    if (sortKey === undefined) {
      const keys = (await db.notes.filter(note => !note.deleted && note.pinned === pinned).toArray()).toSorted(compareByKey).map(note => note.sortKey)
      sortKey = keyBetween(null, keys[0], keys.slice(1))
    }

    const record: NoteRecord = {
      ...newSyncState(),
      deleted: false,
      groupId: values.groupId ?? null,
      type: values.type,
      title: values.title ?? "",
      text: values.type === "Text" ? values.text ?? "" : null,
      items: values.type === "Checklist" ? values.items ?? [] : null,
      sortKey,
      pinned
    }

    await db.notes.add(record)
    return record.id
  })
}

/**
 * Changes some fields of a live note. A function receives the current record, for changes that depend on it (like toggling an entry).
 * @returns False when the note doesn't exist or is deleted.
 */
export async function editNote(
  db: NotesDatabase,
  id: string,
  changes: Partial<Omit<NoteFields, "deleted">> | ((note: NoteRecord) => Partial<Omit<NoteFields, "deleted">>)
): Promise<boolean> {
  return db.transaction("rw", db.notes, async() => {
    const record = await db.notes.get(id)
    if (!record || record.deleted) {
      return false
    }

    Object.assign(record, typeof changes === "function" ? changes(record) : changes)
    touch(record)
    await db.notes.put(record)
    return true
  })
}

export async function removeNote(db: NotesDatabase, id: string) {
  await db.transaction("rw", db.notes, async() => {
    const record = await db.notes.get(id)
    if (!record || record.deleted) {
      return
    }

    if (isLocalOnly(record)) {
      await db.notes.delete(id)
      return
    }

    // Like the server's tombstone: the content goes
    Object.assign(record, { deleted: true, groupId: null, title: "", text: null, items: null })
    touch(record)
    await db.notes.put(record)
  })
}

/**
 * Brings a deleted note back with its own id, from its history. The push is an update of the server's tombstone (`revision`, the delete's), which
 * the server applies as a restore; a note that was purged meanwhile is simply created again.
 * @returns False when the note is live: it was brought back already.
 */
export async function restoreNote(db: NotesDatabase, id: string, revision: number, fields: Omit<NoteFields, "deleted">): Promise<boolean> {
  return db.transaction("rw", db.notes, async() => {
    const record = await db.notes.get(id)
    if (record && !record.deleted) {
      return false
    }

    // A local delete that wasn't confirmed yet keeps its sync state: it is undone by the next push
    if (record) {
      Object.assign(record, { ...fields, deleted: false })
      touch(record)
      await db.notes.put(record)
      return true
    }

    const tombstone: NoteFields = { deleted: true, groupId: null, type: fields.type, title: "", text: null, items: null, sortKey: fields.sortKey, pinned: fields.pinned }
    await db.notes.add({ ...newSyncState(), id, serverRevision: revision, base: tombstone, ...fields, deleted: false })
    return true
  })
}

/**
 * Adds a group at the end of the list.
 * @returns The new group's id.
 */
export async function addGroup(db: NotesDatabase, name: string): Promise<string> {
  return db.transaction("rw", db.groups, async() => {
    const keys = (await db.groups.filter(group => !group.deleted).toArray()).toSorted(compareByKey).map(group => group.sortKey)
    const record: GroupRecord = { ...newSyncState(), deleted: false, name, sortKey: keyBetween(keys.at(-1), null), hiddenFromHome: false }
    await db.groups.add(record)
    return record.id
  })
}

/**
 * Changes some fields of a live group: its name, its place in the order, or whether the home page shows its notes.
 * @returns False when the group doesn't exist or is deleted.
 */
export async function editGroup(db: NotesDatabase, id: string, changes: Partial<Omit<GroupFields, "deleted">>): Promise<boolean> {
  return db.transaction("rw", db.groups, async() => {
    const record = await db.groups.get(id)
    if (!record || record.deleted) {
      return false
    }

    Object.assign(record, changes)
    touch(record)
    await db.groups.put(record)
    return true
  })
}

/**
 * Deletes a group; its notes are kept without a group.
 */
export async function removeGroup(db: NotesDatabase, id: string) {
  await db.transaction("rw", db.groups, db.notes, async() => {
    const record = await db.groups.get(id)
    if (!record || record.deleted) {
      return
    }

    if (isLocalOnly(record)) {
      await db.groups.delete(id)
    } else {
      record.deleted = true
      touch(record)
      await db.groups.put(record)
    }

    // The server moves the notes out of the group when it applies the delete, so this isn't a note change to push: the base changes too
    await db.notes.toCollection().modify(note => {
      if (note.groupId === id) {
        note.groupId = null
        note.localVersion++
      }

      if (note.base?.groupId === id) {
        note.base.groupId = null
      }
    })
  })
}
// #endregion
