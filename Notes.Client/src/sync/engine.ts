import type {
  DashboardChangeData,
  DashboardData,
  GroupChangeData,
  GroupData,
  HistoryPullResponse,
  NoteChangeData,
  NoteData,
  NoticeData,
  SyncPullResponse,
  SyncPushRequest,
  SyncPushResponse,
  SyncResultStatus
} from "@/models/api.ts"
import type { Table } from "dexie"
import { v7 as uuidv7 } from "uuid"
import { isReadOnly, MetaKeys, type NoteRecord, type NotesDatabase, type NoteSharingState, notShared, type SentChange, type SyncState } from "@/db/database.ts"
import { ApiError } from "@/services/apiError.ts"
import { type HistoryQuery, pullHistory } from "@/sync/history.ts"
import { compareByKey, keyBetween, repairTies } from "@/sync/keys.ts"
import {
  conflictCopy,
  type DashboardFields,
  dashboardsEqual,
  type GroupFields,
  groupsEqual,
  mergeDashboard,
  mergeGroup,
  mergeNote,
  type NoteFields,
  notesEqual
} from "@/sync/merge.ts"

export interface SyncApi {
  pull: (since: number) => Promise<SyncPullResponse>
  push: (request: SyncPushRequest) => Promise<SyncPushResponse>
  // The note history; without it the engine keeps no copy
  history?: (query: HistoryQuery) => Promise<HistoryPullResponse>
}

export type SyncStatus = "idle" | "syncing" | "offline" | "error"

export interface SyncEngineState {
  status: SyncStatus
  // The error code of the last failed run, when the server sent one
  errorCode?: string
}

export interface SyncEngineOptions {
  db: NotesDatabase
  api: SyncApi
  // The lock that keeps the runs of one user's tabs apart
  lockName: string
  // navigator.locks; without it, runs are only single-flight within this tab
  locks?: Pick<LockManager, "request">
  // The title suffix of conflict copies, in the current language
  conflictSuffix: () => string
  isOnline?: () => boolean
  onState?: (state: SyncEngineState) => void
  // Every pull brings all of the notices that this device should show
  onNotices?: (notices: NoticeData[]) => void
}

// #region Limits
// SyncService's limit on changes per push
const MAX_BATCH_CHANGES = 200
// Keeps a push far below Kestrel's 30 MB body limit (a character is at most 3 bytes in UTF-8)
const MAX_BATCH_CHARS = 4_000_000
const MAX_MERGES_PER_RUN = 3
const MAX_UNCONFIRMED = 5
// Push and pull passes per run; another pass runs when something changed during the last one
const MAX_PASSES = 5
// How long after the last edit it is sent, until the first pull brings the server's setting
const EDIT_DELAY = 1500
const POLL_INTERVAL = 60_000
const MIN_BACKOFF = 2000
const MAX_BACKOFF = 300_000
// History pages per run (200 versions each); the rest come with the next run
const MAX_HISTORY_PAGES = 25
// #endregion

interface EntityData {
  id: string
  revision: number
  deleted: boolean
  createdAt: string
  updatedAt: string
}

type SyncRecord<F, D, C> = F & SyncState<F, D, C>

/**
 * What the engine needs to know about groups, notes and dashboards.
 */
interface Kind<F extends { deleted: boolean }, D extends EntityData, C> {
  table: Table<SyncRecord<F, D, C>, string>
  fields: (source: F | D | C) => F
  change: (record: SyncRecord<F, D, C>) => C
  equal: (a: F, b: F) => boolean
  // `server` are the fields of `entity`
  merge: (base: F | null, local: F, server: F, record: SyncState<F, D, C> & Partial<NoteSharingState>, entity: D) => { fields: F, conflict: boolean }
  // What the server says about a record besides its fields: taken over from every version of it, and never merged
  state?: (entity: D) => object
  // Nobody can go on typing in it, so nothing has to wait for the editor
  isReadOnly?: (entity: D) => boolean
  // A delete undone by a merge needs a full pull (groups: the local delete moved the notes out of the group)
  fullPullOnRevive: boolean
}

interface Batch {
  request: SyncPushRequest
  groups: Map<string, SentChange<GroupChangeData>>
  notes: Map<string, SentChange<NoteChangeData>>
  dashboards: Map<string, SentChange<DashboardChangeData>>
}

/**
 * Syncs one user's local database with the server. All merge policy lives here and in `merge.ts`; the server only checks revisions.
 */
export class SyncEngine {
  private readonly options: SyncEngineOptions
  private readonly groups: Kind<GroupFields, GroupData, GroupChangeData>
  private readonly notes: Kind<NoteFields, NoteData, NoteChangeData>
  private readonly dashboards: Kind<DashboardFields, DashboardData, DashboardChangeData>
  // Notes open in the editor of this tab
  private readonly held = new Set<string>()
  private running: Promise<boolean> | undefined
  private again = false
  private fullPull = false
  private stopped = false
  private listening = false
  private failures = 0
  // The server's setting for EDIT_DELAY
  private editDelay = EDIT_DELAY
  // The newest revision that the server announced and nobody looked at yet
  private announced: number | undefined
  private following: Promise<void> | undefined
  private retryTimer: ReturnType<typeof setTimeout> | undefined
  private editTimer: ReturnType<typeof setTimeout> | undefined
  private pollTimer: ReturnType<typeof setInterval> | undefined

  constructor(options: SyncEngineOptions) {
    this.options = options
    this.groups = {
      table: options.db.groups,
      fields: ({ deleted, name, sortKey, hiddenFromHome }) => ({ deleted, name, sortKey, hiddenFromHome }),
      change: record => ({
        id: record.id,
        baseRevision: record.serverRevision,
        deleted: record.deleted,
        name: record.name,
        sortKey: record.sortKey,
        hiddenFromHome: record.hiddenFromHome
      }),
      equal: groupsEqual,
      merge: (base, local, server) => ({ fields: mergeGroup(base, local, server), conflict: false }),
      fullPullOnRevive: true
    }
    this.notes = {
      table: options.db.notes,
      fields: source => ({
        deleted: source.deleted,
        groupId: source.groupId ?? null,
        type: source.type,
        title: source.title,
        text: source.text ?? null,
        items: source.items ?? null,
        sortKey: source.sortKey,
        pinned: source.pinned
      }),
      change: record => record.deleted
        // The server checks only the id of a delete
        ? { id: record.id, baseRevision: record.serverRevision, deleted: true, groupId: null, type: record.type, title: "", text: null, items: null, sortKey: record.sortKey, pinned: record.pinned }
        : {
            id: record.id,
            baseRevision: record.serverRevision,
            deleted: false,
            groupId: record.groupId,
            type: record.type,
            title: record.title,
            text: record.text,
            items: record.items,
            sortKey: record.sortKey,
            pinned: record.pinned
          },
      equal: notesEqual,
      merge: (base, local, server, record, entity) => mergeNote(base, local, server, {
        shared: [record, entity].some(note => note.sharedBy || note.sharing),
        readOnly: isReadOnly(entity)
      }),
      state: note => ({ sharedBy: note.sharedBy ?? null, sharing: note.sharing ?? null }),
      isReadOnly,
      fullPullOnRevive: false
    }
    this.dashboards = {
      table: options.db.dashboards,
      fields: ({ deleted, name, sortKey, columns, rows, items }) => ({ deleted, name, sortKey, columns, rows, items }),
      change: record => ({
        id: record.id,
        baseRevision: record.serverRevision,
        deleted: record.deleted,
        name: record.name,
        sortKey: record.sortKey,
        columns: record.columns,
        rows: record.rows,
        items: record.items
      }),
      equal: dashboardsEqual,
      merge: (base, local, server) => ({ fields: mergeDashboard(base, local, server), conflict: false }),
      fullPullOnRevive: false
    }
  }

  // #region Triggers
  /**
   * Starts the automatic runs: back online, the page becoming visible, and every minute while visible.
   */
  start() {
    this.stopped = false
    this.listening = true
    globalThis.addEventListener("online", this.onOnline)
    globalThis.addEventListener("focus", this.onVisible)
    document.addEventListener("visibilitychange", this.onVisible)
    this.pollTimer = setInterval(this.onVisible, POLL_INTERVAL)
  }

  /**
   * Stops the automatic runs. A run in progress still finishes.
   */
  stop() {
    this.stopped = true
    if (this.listening) {
      this.listening = false
      globalThis.removeEventListener("online", this.onOnline)
      globalThis.removeEventListener("focus", this.onVisible)
      document.removeEventListener("visibilitychange", this.onVisible)
    }

    clearInterval(this.pollTimer)
    clearTimeout(this.editTimer)
    clearTimeout(this.retryTimer)
    this.pollTimer = this.editTimer = this.retryTimer = undefined
  }

  /**
   * Stops, then waits for a run in progress (before the database is deleted).
   */
  async dispose() {
    this.stop()
    await this.running
  }

  /**
   * Runs after a local edit, once the edits pause. While waiting to retry after a failure, the retry runs instead.
   */
  schedule() {
    if (this.stopped || this.retryTimer) {
      return
    }

    clearTimeout(this.editTimer)
    this.editTimer = setTimeout(() => {
      this.editTimer = undefined
      void this.run()
    }, this.editDelay)
  }

  /**
   * The server announced that the user's data is at this revision. Runs unless this device is there already, as after its own changes.
   */
  announce(revision: number): Promise<void> {
    this.announced = revision
    return this.following ??= this.follow().finally(() => {
      this.following = undefined
    })
  }

  /**
   * Looks for changes, unless a run is in progress or waiting to be retried.
   */
  poll() {
    if (!this.stopped && !this.retryTimer && !this.running) {
      void this.run()
    }
  }

  /**
   * Runs now, even while waiting to retry after a failure.
   */
  syncNow(): Promise<boolean> {
    this.failures = 0
    return this.run()
  }
  // #endregion

  // #region Editor
  /**
   * Keeps server changes to a note open in the editor in `pendingServer`, so they don't change it while it is edited.
   */
  hold(id: string) {
    this.held.add(id)
  }

  /**
   * Merges the server changes kept while the note was open in the editor.
   */
  async release(id: string) {
    this.held.delete(id)

    const { db } = this.options
    const merged = await db.transaction("rw", db.notes, async() => {
      const record = await db.notes.get(id)
      const pending = record?.pendingServer
      if (!record || !pending) {
        return false
      }

      record.pendingServer = null
      await this.applyServerVersion(this.notes, record, pending)
      return true
    })

    if (merged) {
      this.schedule()
    }
  }
  // #endregion

  // #region Running
  /**
   * Pushes the local changes and pulls the server's. Single-flight: a call during a run makes it do another pass.
   * @returns Whether the run succeeded.
   */
  run(): Promise<boolean> {
    if (this.running) {
      this.again = true
      return this.running
    }

    this.running = this.runExclusive().finally(() => {
      this.running = undefined
      if (this.again && !this.stopped) {
        this.again = false
        this.schedule()
      }
    })

    return this.running
  }

  private async follow() {
    while (this.announced !== undefined) {
      // A run in progress may bring it
      await this.running
      const revision = this.announced
      this.announced = undefined

      // Its last run failed, but the server is there now. A revision below the cursor is news too: the database was restored
      if (!this.stopped && (this.retryTimer || await this.cursor() !== revision)) {
        await this.run()
      }
    }
  }

  private readonly onOnline = () => {
    void this.syncNow()
  }

  private readonly onVisible = () => {
    if (document.visibilityState === "visible") {
      this.poll()
    }
  }

  private async runExclusive(): Promise<boolean> {
    clearTimeout(this.retryTimer)
    this.retryTimer = undefined

    if (this.options.isOnline?.() === false) {
      this.setState({ status: "offline" })
      return false
    }

    this.setState({ status: "syncing" })
    try {
      const { locks, lockName } = this.options
      const work = async() => {
        await this.passes()
        await this.pullHistory()
      }

      await (locks ? locks.request(lockName, work) : work())
      this.failures = 0
      this.setState({ status: "idle" })
      return true
    } catch(error) {
      this.fail(error)
      return false
    }
  }

  private async passes() {
    // Pushes per record in this run: the first one plus at most MAX_MERGES_PER_RUN after merges
    const sends = new Map<string, number>()
    for (let pass = 0; pass < MAX_PASSES; pass++) {
      this.again = false
      await this.push(sends)
      // Repaired ties are local changes too
      if (await this.pull()) {
        this.again = true
      }

      if (!this.again) {
        return
      }
    }
  }

  private fail(error: unknown) {
    const apiError = error instanceof ApiError ? error : undefined
    if (!apiError) {
      console.error(error)
    }

    // The session is gone: the API layer opens the login page, and the local data stays
    if (apiError?.status === 401) {
      this.stop()
      this.setState({ status: "idle" })
      return
    }

    // Network errors, 5xx and 429 (and anything else) back off
    if (!this.stopped) {
      this.failures++
      const delay = Math.min(MIN_BACKOFF * 2 ** (this.failures - 1), MAX_BACKOFF)
      clearTimeout(this.retryTimer)
      this.retryTimer = setTimeout(() => {
        this.retryTimer = undefined
        void this.run()
      }, delay)
    }

    this.setState({ status: apiError && apiError.status === undefined ? "offline" : "error", errorCode: apiError?.code })
  }

  private setState(state: SyncEngineState) {
    this.options.onState?.(state)
  }
  // #endregion

  // #region Push
  private async push(sends: Map<string, number>) {
    for (;;) {
      const batch = await this.prepareBatch(sends)
      if (!batch) {
        return
      }

      const response = await this.options.api.push(batch.request)
      await this.applyResults(batch, response)
    }
  }

  /**
   * Picks the next batch of dirty records, groups first, and saves what is sent before sending it.
   */
  private async prepareBatch(sends: Map<string, number>): Promise<Batch | undefined> {
    const { db } = this.options
    return db.transaction("rw", db.groups, db.notes, db.dashboards, async() => {
      const batch: Batch = { request: { groups: [], notes: [], dashboards: [] }, groups: new Map(), notes: new Map(), dashboards: new Map() }
      let count = 0
      let chars = 0

      const fits = (payload: unknown) => {
        if (count >= MAX_BATCH_CHANGES) {
          return false
        }

        const size = JSON.stringify(payload).length
        if (count > 0 && chars + size > MAX_BATCH_CHARS) {
          return false
        }

        count++
        chars += size
        return true
      }

      const take = async <F extends { deleted: boolean }, D extends EntityData, C>(kind: Kind<F, D, C>, payloads: C[], sent: Map<string, SentChange<C>>) => {
        for (const record of await kind.table.where("dirty").equals(1).toArray()) {
          // Rejected records wait for the next local edit; notes with a pending server version wait for the editor to close
          if (record.syncError || record.pendingServer || (sends.get(record.id) ?? 0) > MAX_MERGES_PER_RUN) {
            continue
          }

          const payload = kind.change(record)
          if (!fits(payload)) {
            return false
          }

          record.sent = this.sentChange(kind, record, payload)
          await kind.table.put(record)
          payloads.push(payload)
          sent.set(record.id, record.sent)
          sends.set(record.id, (sends.get(record.id) ?? 0) + 1)
        }

        return true
      }

      // Dashboards last, like the server: their items may name the notes of the same push
      if (await take(this.groups, batch.request.groups, batch.groups) && await take(this.notes, batch.request.notes, batch.notes)) {
        await take(this.dashboards, batch.request.dashboards, batch.dashboards)
      }

      return count > 0 ? batch : undefined
    })
  }

  /**
   * A record sent again before its last response arrived keeps the earlier payloads: the server may already have one of them.
   */
  private sentChange<F extends { deleted: boolean }, D extends EntityData, C>(kind: Kind<F, D, C>, record: SyncRecord<F, D, C>, payload: C): SentChange<C> {
    const fields = kind.fields(payload)
    const previous = record.sent ? [record.sent.payload, ...record.sent.unconfirmed] : []
    return {
      localVersion: record.localVersion,
      payload,
      unconfirmed: previous.filter(earlier => !kind.equal(kind.fields(earlier), fields)).slice(0, MAX_UNCONFIRMED)
    }
  }

  private async applyResults(batch: Batch, response: SyncPushResponse) {
    const { db } = this.options
    await db.transaction("rw", db.groups, db.notes, db.dashboards, async() => {
      for (const result of response.groups) {
        await this.applyResult(this.groups, result.id, result.status, result.group ?? undefined, result.error, batch.groups.get(result.id))
      }

      for (const result of response.notes) {
        await this.applyResult(this.notes, result.id, result.status, result.note ?? undefined, result.error, batch.notes.get(result.id))
      }

      for (const result of response.dashboards) {
        await this.applyResult(this.dashboards, result.id, result.status, result.dashboard ?? undefined, result.error, batch.dashboards.get(result.id))
      }
    })
  }

  private async applyResult<F extends { deleted: boolean }, D extends EntityData, C>(
    kind: Kind<F, D, C>,
    id: string,
    status: SyncResultStatus,
    entity: D | undefined,
    error: string | null | undefined,
    sent: SentChange<C> | undefined
  ) {
    const record = await kind.table.get(id)
    if (!record || !sent) {
      return
    }

    if (status === "Rejected") {
      record.sent = null
      // Only the rejected version waits for an edit; a newer one is pushed
      if (record.localVersion === sent.localVersion) {
        record.syncError = error ?? "Invalid"
      }

      await kind.table.put(record)
      return
    }

    if (!entity) {
      // An applied delete of a record the server never had
      if (record.deleted) {
        await kind.table.delete(id)
      } else {
        Object.assign(record, { sent: null, base: null, serverRevision: null })
        await kind.table.put(record)
      }

      return
    }

    // Applied: the server has the payload, so merging against it keeps only the edits made since it was sent. Conflict: the server has a newer version.
    await (status === "Applied"
      ? this.reconcile(kind, record, entity, kind.fields(sent.payload))
      : this.applyServerVersion(kind, record, entity))
  }
  // #endregion

  // #region Pull
  /**
   * Pulls the changes since the cursor, repairs sort key ties and saves the new cursor, in one transaction.
   * @returns Whether ties were repaired, which makes local changes to push.
   */
  private async pull(): Promise<boolean> {
    const { db, api } = this.options
    const response = await api.pull(this.fullPull ? 0 : await this.cursor())
    this.options.onNotices?.(response.notices)

    // A server before 1.17 doesn't say it
    this.editDelay = response.sendAfterMilliseconds ?? EDIT_DELAY

    return db.transaction("rw", db.groups, db.notes, db.dashboards, db.meta, async() => {
      for (const group of response.groups) {
        await this.applyPulled(this.groups, group, response.full)
      }

      for (const note of response.notes) {
        await this.applyPulled(this.notes, note, response.full)
      }

      for (const dashboard of response.dashboards) {
        await this.applyPulled(this.dashboards, dashboard, response.full)
      }

      if (response.full) {
        await this.dropMissing(response)
      }

      const repaired = await this.repairTies()
      await db.meta.bulkPut([
        { key: MetaKeys.cursor, value: response.cursor },
        { key: MetaKeys.lastSyncAt, value: new Date().toISOString() },
        { key: MetaKeys.notices, value: response.notices }
      ])
      this.fullPull = false
      return repaired
    })
  }

  // The server revision that the local data is at
  private async cursor() {
    return Number((await this.options.db.meta.get(MetaKeys.cursor))?.value ?? 0)
  }

  private async applyPulled<F extends { deleted: boolean }, D extends EntityData, C>(kind: Kind<F, D, C>, entity: D, full: boolean) {
    const record = await kind.table.get(entity.id)
    if (!record) {
      if (!entity.deleted) {
        const fields = kind.fields(entity)
        await kind.table.add({
          ...fields,
          id: entity.id,
          createdAt: entity.createdAt,
          updatedAt: entity.updatedAt,
          dirty: 0,
          localVersion: 0,
          serverRevision: entity.revision,
          base: fields,
          sent: null,
          pendingServer: null,
          syncError: null,
          ...kind.state?.(entity)
        } as SyncRecord<F, D, C>)
      }

      return
    }

    // Nothing new; a full pull still corrects a record without local changes
    const latest = record.pendingServer?.revision ?? record.serverRevision
    if (latest !== null && entity.revision <= latest && (record.dirty || !full)) {
      // After an update that stores more about it
      if (kind.state && entity.revision === latest) {
        await kind.table.put(Object.assign(record, kind.state(entity)))
      }

      return
    }

    await this.applyServerVersion(kind, record, entity)
  }

  /**
   * After a full pull: records without local changes that the server no longer has are dropped.
   */
  private async dropMissing(response: SyncPullResponse) {
    const { db } = this.options
    const groupIds = new Set(response.groups.map(group => group.id))
    await db.groups.filter(group => !group.dirty && !groupIds.has(group.id)).delete()

    const dashboardIds = new Set(response.dashboards.map(dashboard => dashboard.id))
    await db.dashboards.filter(dashboard => !dashboard.dirty && !dashboardIds.has(dashboard.id)).delete()

    const noteIds = new Set(response.notes.map(note => note.id))
    await db.notes.filter(note => !note.dirty && !noteIds.has(note.id)).delete()
  }

  /**
   * Gives every live note, group and dashboard a distinct, valid sort key (keys.ts). Pinned and other notes are ordered apart, so a key may repeat across the two. The re-keyed records are pushed like local edits.
   */
  private async repairTies(): Promise<boolean> {
    const { db } = this.options
    const notes = await this.repairTable(db.notes, note => note.pinned)
    const groups = await this.repairTable(db.groups)
    const dashboards = await this.repairTable(db.dashboards)
    return notes || groups || dashboards
  }

  // sectionOf: the records ordered together
  private async repairTable<T extends { id: string, sortKey: string, deleted: boolean, localVersion: number, dirty: 0 | 1 }>(table: Table<T, string>, sectionOf: (record: T) => unknown = () => undefined) {
    const records = await table.filter(record => !record.deleted).toArray()
    const changes = new Map([...Map.groupBy(records, sectionOf).values()].flatMap(section => [...repairTies(section)]))
    for (const record of records) {
      const sortKey = changes.get(record.id)
      if (sortKey === undefined) {
        continue
      }

      record.sortKey = sortKey
      record.localVersion++
      record.dirty = 1
      await table.put(record)
    }

    return changes.size > 0
  }
  // #endregion

  // #region History
  /**
   * Brings the local copy of the history up to date. It never fails the run: the notes are synced already, and the next run continues where this
   * one stopped. Only a lost session (401) fails it, like any other request.
   */
  private async pullHistory() {
    const { db, api } = this.options
    if (!api.history) {
      return
    }

    try {
      await pullHistory(db, query => api.history!(query), MAX_HISTORY_PAGES)
    } catch(error) {
      if (error instanceof ApiError && error.status === 401) {
        throw error
      }

      console.warn("History sync failed.", error)
    }
  }
  // #endregion

  // #region Merging
  /**
   * Brings a record up to a newer server version: from a pull, a Conflict, or the editor closing.
   */
  private async applyServerVersion<F extends { deleted: boolean }, D extends EntityData, C>(kind: Kind<F, D, C>, record: SyncRecord<F, D, C>, entity: D) {
    const server = kind.fields(entity)

    // Our own change, applied by a request whose response was lost (echo detection)
    const sent = record.sent
    const echo = sent ? [sent.payload, ...sent.unconfirmed].map(payload => kind.fields(payload)).find(fields => kind.equal(fields, server)) : undefined

    // A conflict copy would take the text away from under someone who is typing it, so it waits until the editor closes
    if (!echo && this.held.has(record.id) && record.dirty && !kind.isReadOnly?.(entity) && kind.merge(record.base, kind.fields(record), server, record, entity).conflict) {
      record.sent = null
      record.pendingServer = entity
      await kind.table.put(Object.assign(record, kind.state?.(entity)))
      return
    }

    const waited = record.pendingServer !== null
    await this.reconcile(kind, record, entity, echo ?? record.base)
    // Its edits weren't pushed meanwhile
    if (waited && record.dirty) {
      this.again = true
    }
  }

  /**
   * Merges the local fields with a server version, based on `mergeBase`, and makes that version the record's base.
   */
  private async reconcile<F extends { deleted: boolean }, D extends EntityData, C>(kind: Kind<F, D, C>, record: SyncRecord<F, D, C>, entity: D, mergeBase: F | null) {
    const server = kind.fields(entity)
    const local = kind.fields(record)
    const { fields, conflict } = record.dirty ? kind.merge(mergeBase, local, server, record, entity) : { fields: server, conflict: false }
    const atServer = kind.equal(fields, server)

    if (atServer && server.deleted) {
      // A tombstone: nothing to keep
      await kind.table.delete(record.id)
    } else {
      const next = atServer ? server : fields
      if (!kind.equal(next, local)) {
        Object.assign(record, next)
        record.localVersion++
      }

      if (kind.fullPullOnRevive && local.deleted && !next.deleted) {
        this.fullPull = true
      }

      Object.assign(record, {
        base: server,
        serverRevision: entity.revision,
        createdAt: entity.createdAt,
        updatedAt: atServer ? entity.updatedAt : record.updatedAt,
        sent: null,
        pendingServer: null,
        dirty: atServer ? 0 : 1
      }, kind.state?.(entity))

      if (atServer) {
        record.syncError = null
      }

      await kind.table.put(record)
    }

    // The original took the server's version; the local one goes to a new note
    if (conflict) {
      await this.addConflictCopy(local as unknown as NoteFields, record as unknown as NoteRecord)
    }
  }

  // The copy goes right after the original's key, among the notes of its own part (pinned or not)
  private async addConflictCopy(local: NoteFields, original: NoteRecord) {
    const { db } = this.options
    const following = (await db.notes.filter(note => !note.deleted && note.id !== original.id && note.pinned === local.pinned).toArray())
      .filter(note => compareByKey(note, original) > 0)
      .toSorted(compareByKey)
      .map(note => note.sortKey)

    const now = new Date().toISOString()
    await db.notes.add({
      ...conflictCopy(local, this.options.conflictSuffix(), keyBetween(original.sortKey, following[0], following.slice(1))),
      // The user's own, also when the original isn't
      ...notShared(),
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
    })
  }
  // #endregion
}
