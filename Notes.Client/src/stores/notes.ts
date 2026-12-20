/* eslint-disable unicorn/no-this-outside-of-class */
import type { NoteType } from "@/models/api.ts"
import type { GroupFields, NoteFields } from "@/sync/merge.ts"
import { liveQuery, type Subscription } from "dexie"
import { defineStore } from "pinia"
import { markRaw } from "vue"
import {
  addGroup,
  addNote,
  currentDatabase,
  editGroup,
  editNote,
  type GroupRecord,
  type NoteRecord,
  type NotesDatabase,
  removeGroup,
  removeNote,
  restoreGroup,
  restoreNote
} from "@/db/database.ts"
import { useSyncStore } from "@/stores/sync.ts"
import { compareByKey } from "@/sync/keys.ts"

type NoteChanges = Partial<Omit<NoteFields, "deleted">>
type GroupChanges = Partial<Omit<GroupFields, "deleted">>

let subscription: Subscription | undefined

// Pinned notes first, each part in its manual order
function compareNotes(a: NoteRecord, b: NoteRecord) {
  return Number(b.pinned) - Number(a.pinned) || compareByKey(a, b)
}

/**
 * The signed-in user's notes and groups, read from the local database. Every change goes to the database first, then syncs.
 */
export const useNotesStore = defineStore("notes", {
  state: () => ({
    // Replaced as a whole on every database change, so the records aren't made deeply reactive
    notes: markRaw<NoteRecord[]>([]),
    groups: markRaw<GroupRecord[]>([]),
    // The database was read at least once
    loaded: false
  }),
  getters: {
    // Live notes in display order: pinned first, each part in its manual order
    liveNotes(): NoteRecord[] {
      return this.notes.filter(note => !note.deleted).toSorted(compareNotes)
    },
    // The live notes of the home page: those of groups hidden from it are left out
    homeNotes(): NoteRecord[] {
      const hidden = new Set(this.groups.filter(group => group.hiddenFromHome).map(group => group.id))
      return hidden.size === 0 ? this.liveNotes : this.liveNotes.filter(note => note.groupId === null || !hidden.has(note.groupId))
    },
    // Live groups in their manual order
    liveGroups(): GroupRecord[] {
      return this.groups.filter(group => !group.deleted).toSorted(compareByKey)
    },
    // Local changes the server doesn't have yet
    unsyncedCount(): number {
      return this.notes.filter(note => note.dirty).length + this.groups.filter(group => group.dirty).length
    },
    // Local changes the server rejected; they wait for the next edit
    rejectedCount(): number {
      return this.notes.filter(note => note.syncError).length + this.groups.filter(group => group.syncError).length
    }
  },
  actions: {
    /**
     * Follows the database's changes, including those made by other tabs.
     */
    bind(db: NotesDatabase) {
      this.unbind()
      subscription = liveQuery(() => Promise.all([db.notes.toArray(), db.groups.toArray()])).subscribe({
        next: ([notes, groups]) => {
          this.notes = markRaw(notes)
          this.groups = markRaw(groups)
          this.loaded = true
        },
        error: error => console.error(error)
      })
    },
    unbind() {
      subscription?.unsubscribe()
      subscription = undefined
      this.$reset()
    },
    // #region Edits
    /**
     * @returns The new note's id.
     */
    async addNote(values: NoteChanges & { type: NoteType }) {
      const id = await addNote(currentDatabase(), values)
      useSyncStore().schedule()
      return id
    },
    /**
     * Changes some fields of a note. A function receives the current record, for changes that depend on it.
     */
    async updateNote(id: string, changes: NoteChanges | ((note: NoteRecord) => NoteChanges)) {
      if (await editNote(currentDatabase(), id, changes)) {
        useSyncStore().schedule()
      }
    },
    async deleteNote(id: string) {
      await removeNote(currentDatabase(), id)
      useSyncStore().schedule()
    },
    /**
     * Brings a deleted note back from its history (see `restoreNote`).
     */
    async restoreNote(id: string, revision: number, fields: Omit<NoteFields, "deleted">) {
      const restored = await restoreNote(currentDatabase(), id, revision, fields)
      if (restored) {
        useSyncStore().schedule()
      }

      return restored
    },
    /**
     * @returns The new group's id.
     */
    async addGroup(name: string) {
      const id = await addGroup(currentDatabase(), name)
      useSyncStore().schedule()
      return id
    },
    /**
     * Changes some fields of a group: its name, its place in the order, or whether the home page shows its notes.
     */
    async updateGroup(id: string, changes: GroupChanges) {
      if (await editGroup(currentDatabase(), id, changes)) {
        useSyncStore().schedule()
      }
    },
    async deleteGroup(id: string) {
      await removeGroup(currentDatabase(), id)
      useSyncStore().schedule()
    },
    /**
     * Brings a deleted group back from its history, with the given notes (see `restoreGroup`).
     */
    async restoreGroup(id: string, revision: number, fields: Omit<GroupFields, "deleted">, noteIds: readonly string[]) {
      const restored = await restoreGroup(currentDatabase(), id, revision, fields, noteIds)
      if (restored) {
        useSyncStore().schedule()
      }

      return restored
    }
    // #endregion
  }
})
