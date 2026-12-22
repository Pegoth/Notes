/* eslint-disable unicorn/no-this-outside-of-class */
import type { NoticeData } from "@/models/api.ts"
import { defineStore } from "pinia"
import { closeDatabase, countUnsynced, currentDatabase, deleteDatabase, openDatabase } from "@/db/database.ts"
import i18n, { type SupportedLanguages } from "@/plugins/i18n.ts"
import { useApi } from "@/services/api.ts"
import { useNotesStore } from "@/stores/notes.ts"
import { useSessionStore } from "@/stores/session.ts"
import { useSlidersStore } from "@/stores/sliders.ts"
import { SyncEngine, type SyncStatus } from "@/sync/engine.ts"

// The title suffix of conflict copies
const conflictSuffixes: Record<SupportedLanguages, string> = {
  en: " (conflict copy)",
  hu: " (ütköző másolat)"
}

// Kept outside the state, so it isn't made reactive
let engine: SyncEngine | undefined
let firstRun: Promise<boolean> | undefined

// A notice comes back with a new time when its device logs in again
function isSameNotice(a: Pick<NoticeData, "id" | "at">, b: Pick<NoticeData, "id" | "at">) {
  return a.id === b.id && a.at === b.at
}

/**
 * Runs the sync engine for the signed-in user and publishes its state.
 */
export const useSyncStore = defineStore("sync", {
  state: () => ({
    // The user whose local data is open
    userId: undefined as number | undefined,
    status: "idle" as SyncStatus,
    // The error code of the last failed run, when the server sent one
    errorCode: undefined as string | undefined,
    // As of the last pull
    notices: [] as NoticeData[]
  }),
  getters: {
    /**
     * The notices that weren't answered on this device yet, oldest first.
     */
    openNotices(): NoticeData[] {
      const { hiddenNotices } = useSessionStore()
      return this.notices.filter(notice => !hiddenNotices.some(hidden => isSameNotice(hidden, notice)))
    }
  },
  actions: {
    /**
     * Opens the user's local data and starts syncing it.
     * @returns The first run: whether it succeeded.
     */
    start(userId: number): Promise<boolean> {
      if (engine && firstRun && this.userId === userId) {
        return firstRun
      }

      this.stop()
      const db = openDatabase(userId)
      useNotesStore().bind(db)
      useSlidersStore().load(db).catch((error: unknown) => console.error(error))
      engine = new SyncEngine({
        db,
        api: useApi().syncApi,
        lockName: `notes-sync-${userId}`,
        // Missing outside secure contexts (plain http on a LAN address)
        locks: navigator.locks,
        conflictSuffix: () => conflictSuffixes[i18n.global.locale.value as SupportedLanguages] ?? conflictSuffixes.en,
        isOnline: () => navigator.onLine,
        onState: state => {
          this.status = state.status
          this.errorCode = state.errorCode
        },
        onNotices: notices => {
          const session = useSessionStore()
          this.notices = notices
          session.hiddenNotices = session.hiddenNotices.filter(hidden => notices.some(notice => isSameNotice(hidden, notice)))
        }
      })

      this.userId = userId
      engine.start()
      firstRun = engine.run()
      return firstRun
    },
    /**
     * Stops syncing and closes the local data, which stays on the device (the session ended, or logout).
     */
    stop() {
      engine?.stop()
      engine = undefined
      firstRun = undefined
      useNotesStore().unbind()
      useSlidersStore().unload()
      closeDatabase()
      this.$reset()
    },
    // Syncs once local edits pause
    schedule() {
      engine?.schedule()
    },
    syncNow(): Promise<boolean> {
      return engine?.syncNow() ?? Promise.resolve(false)
    },
    // The note editor opened: server changes to the note wait until it closes
    hold(id: string) {
      engine?.hold(id)
    },
    // The note editor closed: merge the server changes that arrived meanwhile
    async release(id: string) {
      await engine?.release(id)
    },
    /**
     * Before logging out: one last sync.
     * @returns The number of local changes the server still doesn't have.
     */
    async finalSync(): Promise<number> {
      if (!engine) {
        return 0
      }

      await engine.syncNow()
      return countUnsynced(currentDatabase())
    },
    /**
     * Deletes the signed-in user's local data (logout, or the device is erased).
     * @param ofUser Whose data, when it may be closed already.
     */
    async deleteLocalData(ofUser?: number) {
      const userId = ofUser ?? this.userId
      await engine?.dispose()
      this.stop()
      if (userId !== undefined) {
        await deleteDatabase(userId)
      }
    }
  }
})
