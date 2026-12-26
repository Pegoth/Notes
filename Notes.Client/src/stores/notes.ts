/* eslint-disable unicorn/no-this-outside-of-class */
import type { NoteType } from "@/models/api.ts"
import type { DashboardFields, GroupFields, NoteFields } from "@/sync/merge.ts"
import { liveQuery, type Subscription } from "dexie"
import { defineStore } from "pinia"
import { markRaw } from "vue"
import {
  addDashboard,
  addGroup,
  addNote,
  currentDatabase,
  type DashboardRecord,
  editDashboard,
  editGroup,
  editNote,
  type GroupRecord,
  type NoteRecord,
  type NotesDatabase,
  removeDashboard,
  removeGroup,
  removeNote,
  restoreGroup,
  restoreNote
} from "@/db/database.ts"
import { useApi } from "@/services/api.ts"
import { TickMoves } from "@/services/tickMoves.ts"
import { useAppStore } from "@/stores/app.ts"
import { useSyncStore } from "@/stores/sync.ts"
import { compareByKey } from "@/sync/keys.ts"
import { placeTicked } from "@/utils/checklistTree.ts"

type NoteChanges = Partial<Omit<NoteFields, "deleted">>
type GroupChanges = Partial<Omit<GroupFields, "deleted">>
type DashboardChanges = Partial<Omit<DashboardFields, "deleted">>

let subscription: Subscription | undefined

// Decided from the stored note, which can have changed during the wait
const tickMoves = new TickMoves((noteId, entryIds) => {
  const mode = useAppStore().moveTicked
  useNotesStore().updateNote(noteId, note => {
    let items = note.items
    if (!items || mode === "off") {
      return undefined
    }

    for (const id of entryIds) {
      items = placeTicked(items, id, mode === "separator") ?? items
    }

    return items === note.items ? undefined : { items }
  }).catch((error: unknown) => console.error(error))
})

// Pinned notes first, each part in its manual order
function compareNotes(a: NoteRecord, b: NoteRecord) {
  return Number(b.pinned) - Number(a.pinned) || compareByKey(a, b)
}

/**
 * The signed-in user's notes, groups and dashboards, read from the local database. Every change goes to the database first, then syncs.
 */
export const useNotesStore = defineStore("notes", {
  state: () => ({
    // Replaced as a whole on every database change, so the records aren't made deeply reactive
    notes: markRaw<NoteRecord[]>([]),
    groups: markRaw<GroupRecord[]>([]),
    dashboards: markRaw<DashboardRecord[]>([]),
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
    // Live dashboards in their manual order
    liveDashboards(): DashboardRecord[] {
      return this.dashboards.filter(dashboard => !dashboard.deleted).toSorted(compareByKey)
    },
    // The dashboard this device shows: the one it chose, or the first one when that is gone
    currentDashboard(): DashboardRecord | undefined {
      const id = useAppStore().dashboardId
      return this.liveDashboards.find(dashboard => dashboard.id === id) ?? this.liveDashboards[0]
    },
    // Local changes the server doesn't have yet
    unsyncedCount(): number {
      return [...this.notes, ...this.groups, ...this.dashboards].filter(record => record.dirty).length
    },
    // Local changes the server rejected; they wait for the next edit
    rejectedCount(): number {
      return [...this.notes, ...this.groups, ...this.dashboards].filter(record => record.syncError).length
    }
  },
  actions: {
    /**
     * Follows the database's changes, including those made by other tabs.
     */
    bind(db: NotesDatabase) {
      this.unbind()
      subscription = liveQuery(() => Promise.all([db.notes.toArray(), db.groups.toArray(), db.dashboards.toArray()])).subscribe({
        next: ([notes, groups, dashboards]) => {
          this.notes = markRaw(notes)
          this.groups = markRaw(groups)
          this.dashboards = markRaw(dashboards)
          this.loaded = true
        },
        error: error => console.error(error)
      })
    },
    unbind() {
      tickMoves.clear()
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
     * Changes some fields of a note. A function receives the current record, for changes that depend on it; undefined from it means that there is nothing to change.
     * @returns False when nothing was changed: also when the note is gone, or it is read-only.
     */
    async updateNote(id: string, changes: NoteChanges | ((note: NoteRecord) => NoteChanges | undefined)) {
      const changed = await editNote(currentDatabase(), id, changes)
      if (changed) {
        useSyncStore().schedule()
      }

      return changed
    },
    /**
     * Moves an entry that was just ticked or unticked to its place, after a wait in which toggling it back cancels that (see `TickMoves`).
     * @param delay In milliseconds.
     */
    moveTickedLater(noteId: string, entryId: string, delay: number) {
      tickMoves.toggled(noteId, entryId, delay)
    },
    /**
     * Makes a received note that is no longer shared the user's own. The server decides it, so the note changes with the next sync.
     */
    async adoptNote(id: string) {
      await useApi().sharesApi.adopt(id)
      await useSyncStore().syncNow()
    },
    /**
     * Deletes a note. With `onlyIf` it looks at the current record first.
     */
    async deleteNote(id: string, onlyIf?: (note: NoteRecord) => boolean) {
      await removeNote(currentDatabase(), id, onlyIf)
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
    },
    /**
     * @returns The new dashboard's id.
     */
    async addDashboard(fields: Pick<DashboardFields, "name" | "columns" | "rows">) {
      const id = await addDashboard(currentDatabase(), fields)
      useSyncStore().schedule()
      return id
    },
    /**
     * Changes some fields of a dashboard. A function receives the current record, for layout changes made from its items.
     */
    async updateDashboard(id: string, changes: DashboardChanges | ((dashboard: DashboardRecord) => DashboardChanges)) {
      if (await editDashboard(currentDatabase(), id, changes)) {
        useSyncStore().schedule()
      }
    },
    async deleteDashboard(id: string) {
      await removeDashboard(currentDatabase(), id)
      useSyncStore().schedule()
    }
    // #endregion
  }
})
