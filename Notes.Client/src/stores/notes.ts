/* eslint-disable unicorn/no-this-outside-of-class */
import type { NoteType } from "@/models/api.ts"
import type { NoteFields } from "@/sync/merge.ts"
import { liveQuery, type Subscription } from "dexie"
import { defineStore } from "pinia"
import { markRaw } from "vue"
import {
  addGroup,
  addNote,
  currentDatabase,
  editNote,
  type GroupRecord,
  type NoteRecord,
  type NotesDatabase,
  removeGroup,
  removeNote,
  renameGroup
} from "@/db/database.ts"
import { useSyncStore } from "@/stores/sync.ts"
import { compareByKey, compareOrdinal } from "@/sync/keys.ts"

type NoteChanges = Partial<Omit<NoteFields, "deleted">>

let subscription: Subscription | undefined
const nameCollator = new Intl.Collator(undefined, { sensitivity: "base", numeric: true })

function compareGroups(a: GroupRecord, b: GroupRecord) {
  return nameCollator.compare(a.name, b.name) || compareOrdinal(a.name, b.name) || compareOrdinal(a.id, b.id)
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
    // Live notes in display order
    liveNotes(): NoteRecord[] {
      return this.notes.filter(note => !note.deleted).toSorted(compareByKey)
    },
    // Live groups by name
    liveGroups(): GroupRecord[] {
      return this.groups.filter(group => !group.deleted).toSorted(compareGroups)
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
     * @returns The new group's id.
     */
    async addGroup(name: string) {
      const id = await addGroup(currentDatabase(), name)
      useSyncStore().schedule()
      return id
    },
    async renameGroup(id: string, name: string) {
      if (await renameGroup(currentDatabase(), id, name)) {
        useSyncStore().schedule()
      }
    },
    async deleteGroup(id: string) {
      await removeGroup(currentDatabase(), id)
      useSyncStore().schedule()
    }
    // #endregion
  }
})
