/* eslint-disable unicorn/no-this-outside-of-class */
import type { NoticeData } from "@/models/api.ts"
import { defineStore } from "pinia"
import { closeDatabase, countUnsynced, currentDatabase, deleteDatabase, MetaKeys, openDatabase } from "@/db/database.ts"
import i18n, { type SupportedLanguages } from "@/plugins/i18n.ts"
import { useApi } from "@/services/api.ts"
import { openSyncEvents } from "@/services/syncEvents.ts"
import { useNotesStore } from "@/stores/notes.ts"
import { useSessionStore } from "@/stores/session.ts"
import { useSlidersStore } from "@/stores/sliders.ts"
import { SyncEngine, type SyncStatus } from "@/sync/engine.ts"
import { LiveUpdates } from "@/sync/liveUpdates.ts"
import { isSameNotice } from "@/utils/notices.ts"

// The title suffix of conflict copies
const conflictSuffixes: Record<SupportedLanguages, string> = {
  en: " (conflict copy)",
  hu: " (ütköző másolat)"
}

// A run that takes longer than this is shown (ms)
const SLOW_RUN = 500

// Kept outside the state, so it isn't made reactive
let engine: SyncEngine | undefined
let live: LiveUpdates | undefined
let firstRun: Promise<boolean> | undefined
let slowTimer: ReturnType<typeof setTimeout> | undefined

/**
 * Runs the sync engine for the signed-in user and publishes its state.
 */
export const useSyncStore = defineStore("sync", {
  state: () => ({
    // The user whose local data is open
    userId: undefined as number | undefined,
    status: "idle" as SyncStatus,
    // The status for the user. Most runs are over at once and would only flicker, so "syncing" shows when the user asked for the run, or once it takes a while.
    shownStatus: "idle" as SyncStatus,
    // The error code of the last failed run, when the server sent one
    errorCode: undefined as string | undefined,
    // As of the last pull, also after a start without a connection
    notices: [] as NoticeData[]
  }),
  getters: {
    /**
     * The notices that weren't dismissed on this device yet, newest first.
     */
    openNotices(): NoticeData[] {
      const { hiddenNotices, readNotices } = useSessionStore()
      return this.notices
        .filter(notice => !hiddenNotices.some(hidden => isSameNotice(hidden, notice)))
        .map(notice => ({ ...notice, read: notice.read || readNotices.some(read => isSameNotice(read, notice)) }))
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
      let hasPulled = false
      db.meta.get(MetaKeys.notices).then(stored => {
        if (stored && !hasPulled && this.userId === userId) {
          this.notices = stored.value as NoticeData[]
        }
      }).catch((error: unknown) => console.error(error))
      // The outcome of the last finished run
      let outcome: SyncStatus = "idle"
      const syncEngine = new SyncEngine({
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
          clearTimeout(slowTimer)
          if (state.status === "syncing") {
            slowTimer = setTimeout(() => {
              this.shownStatus = "syncing"
            }, SLOW_RUN)
            return
          }

          // The server is there again
          if (state.status === "idle" && outcome !== "idle") {
            live?.retry()
          }

          this.shownStatus = outcome = state.status
        },
        onNotices: notices => {
          const session = useSessionStore()
          hasPulled = true
          this.notices = notices
          session.hiddenNotices = session.hiddenNotices.filter(hidden => notices.some(notice => isSameNotice(hidden, notice)))
          session.readNotices = session.readNotices.filter(read => notices.some(notice => isSameNotice(read, notice)))
        }
      })

      this.userId = userId
      engine = syncEngine
      engine.start()
      firstRun = engine.run()
      live = new LiveUpdates({
        open: openSyncEvents,
        isWanted: () => navigator.onLine && document.visibilityState === "visible",
        onRevision: revision => {
          syncEngine.announce(revision).catch((error: unknown) => console.error(error))
        },
        // A sync finds out what happened: the session ended, the device has to be erased, or the server is away
        onLost: () => syncEngine.poll()
      })
      live.start()
      return firstRun
    },
    /**
     * Stops syncing and closes the local data, which stays on the device (the session ended, or logout).
     */
    stop() {
      live?.stop()
      live = undefined
      engine?.stop()
      engine = undefined
      clearTimeout(slowTimer)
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
      if (!engine) {
        return Promise.resolve(false)
      }

      this.shownStatus = "syncing"
      return engine.syncNow()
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
