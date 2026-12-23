import type {
  DashboardChangeData,
  DashboardData,
  DashboardSyncResultData,
  GroupChangeData,
  GroupData,
  GroupSnapshotData,
  GroupSyncResultData,
  HistoryPullResponse,
  NoteChangeData,
  NoteData,
  NoteSnapshotData,
  NoteSyncResultData,
  NoticeData,
  SyncPullResponse,
  SyncPushRequest,
  SyncPushResponse,
  VersionChangeKind,
  VersionData,
  VersionGroupData,
  VersionNoteData
} from "@/models/api.ts"
import type { SyncApi } from "@/sync/engine.ts"
import type { HistoryQuery } from "@/sync/history.ts"
import { ApiError } from "@/services/apiError.ts"
import { isSameContent } from "@/sync/merge.ts"
import { layoutsEqual } from "@/utils/dashboardLayout.ts"

/**
 * An in-memory server with the server's sync rules (docs/architecture/sync.md), for the engine tests. Validation is left to `rejectNote`.
 */
export class FakeSyncServer {
  revision = 0
  purgedRevision = 0
  readonly groups = new Map<string, GroupData>()
  readonly notes = new Map<string, NoteData>()
  readonly dashboards = new Map<string, DashboardData>()
  // Sent with every pull
  notices: NoticeData[] = []
  sendAfterMilliseconds = 1500
  // Every push received, in order
  readonly pushes: SyncPushRequest[] = []
  // Returns an error code to reject a note change
  rejectNote?: (change: NoteChangeData) => string | undefined
  // The history, like the server keeps it (HistoryService, SyncService's History region), oldest first
  versions: FakeVersion[] = []
  versionNotes: VersionNoteData[] = []
  versionGroups: VersionGroupData[] = []
  historyFloor = 0
  mergeWithinMinutes = 10
  historyPageSize = 200
  private nextVersionId = 1
  private nextChangeId = 1
  // The session of the push being applied, and the version its changes go to
  private sessionId = 1
  private version: FakeVersion | undefined

  // The clock of the history merge window
  now = () => Date.now()

  pull(since: number): SyncPullResponse {
    const full = since === 0 || since < this.purgedRevision || since > this.revision
    const rows = <T extends { revision: number, deleted: boolean }>(values: Iterable<T>) =>
      [...values].filter(row => full ? !row.deleted : row.revision > since).toSorted((a, b) => a.revision - b.revision)

    return structuredClone({
      cursor: this.revision,
      full,
      groups: rows(this.groups.values()),
      notes: rows(this.notes.values()),
      dashboards: rows(this.dashboards.values()),
      notices: this.notices,
      sendAfterMilliseconds: this.sendAfterMilliseconds
    })
  }

  /**
   * What another user does to a note that is shared: its content, or how it is shared.
   */
  changeByOther(id: string, changes: Partial<NoteData>) {
    Object.assign(this.notes.get(id)!, changes, { revision: ++this.revision })
  }

  push(request: SyncPushRequest, sessionId = 1): SyncPushResponse {
    this.pushes.push(structuredClone(request))
    this.sessionId = sessionId
    this.version = this.findVersion(request)

    // One new revision per push, and only when something is applied
    let newRevision: number | undefined
    const nextRevision = () => newRevision ??= ++this.revision
    // Notes moved out of a deleted group in this push, with their revision before the move
    const moved = new Map<string, number>()

    const groups = request.groups.map(change => this.pushGroup(change, nextRevision, moved))
    const notes = request.notes.map(change => this.pushNote(change, nextRevision, moved))
    const dashboards = request.dashboards.map(change => this.pushDashboard(change, nextRevision))
    return structuredClone({ groups, notes, dashboards })
  }

  /**
   * Deletes the tombstones whatever their age, like the maintenance job, so older cursors get a full pull. What the history mentions keeps its.
   */
  purge() {
    const mentioned = new Set([...this.versionNotes.map(change => change.noteId), ...this.versionGroups.map(change => change.groupId)])
    for (const rows of [this.groups, this.notes, this.dashboards] as Map<string, { revision: number, deleted: boolean }>[]) {
      for (const [id, row] of rows) {
        if (row.deleted && !mentioned.has(id)) {
          this.purgedRevision = Math.max(this.purgedRevision, row.revision)
          rows.delete(id)
        }
      }
    }
  }

  // #region History
  /**
   * The history pull, at most `historyPageSize` versions a page: the newest page of everything, the versions older than one, or what was written since.
   */
  history(query: HistoryQuery): HistoryPullResponse {
    const before = "before" in query ? query.before : undefined
    const since = "since" in query ? query.since : 0
    const full = before === undefined && (since === 0 || since > this.revision)
    const from = full || before !== undefined ? 0 : since
    const rows = before === undefined && !full
      ? this.versions.filter(version => version.revision > from)
      : this.versions.filter(version => before === undefined || version.id < before).toReversed()

    const page = rows.slice(0, this.historyPageSize)
    const more = page.length < rows.length
    const ids = new Set(page.map(version => version.id))
    const isOnPage = (change: { versionId: number, revision: number }) => ids.has(change.versionId) && change.revision > from
    return structuredClone({
      cursor: before === undefined ? (more && !full ? page.at(-1)!.revision : this.revision) : null,
      full,
      more,
      floor: this.historyFloor,
      versions: page.map(({ sessionId: _, ...version }) => version),
      notes: this.versionNotes.filter(change => isOnPage(change)),
      groups: this.versionGroups.filter(change => isOnPage(change))
    })
  }

  /**
   * Keeps the newest `keep` versions that still change something, like the maintenance job.
   */
  trimHistory(keep: number) {
    const floor = this.versions.filter(version => version.noteCount + version.groupCount > 0).at(-keep)?.id ?? 0
    this.historyFloor = Math.max(this.historyFloor, floor)
    this.versions = this.versions.filter(version => version.id >= this.historyFloor)
    this.versionNotes = this.versionNotes.filter(change => change.versionId >= this.historyFloor)
    this.versionGroups = this.versionGroups.filter(change => change.versionId >= this.historyFloor)
  }

  // The version that a push continues (SyncService.FindVersion)
  private findVersion(request: SyncPushRequest): FakeVersion | undefined {
    const version = this.versions.at(-1)
    if (!version ||
      version.sessionId !== this.sessionId ||
      this.mergeWithinMinutes <= 0 ||
      this.now() - Date.parse(version.updatedAt) > this.mergeWithinMinutes * 60_000) {
      return undefined
    }

    const deletedGroups = new Set(request.groups.filter(change => change.deleted).map(change => change.id))
    const startsNew = (change: { id: string, deleted: boolean } | undefined, kind: VersionChangeKind) => change !== undefined && (change.deleted || kind === "Deleted")
    const held = this.versionGroups.some(stored => stored.versionId === version.id && startsNew(request.groups.find(change => change.id === stored.groupId), stored.kind)) ||
      this.versionNotes.some(stored => stored.versionId === version.id &&
        (startsNew(request.notes.find(change => change.id === stored.noteId), stored.kind) || deletedGroups.has(this.notes.get(stored.noteId)?.groupId ?? "")))
    return held ? undefined : version
  }

  // The version of the push, as just written
  private touchVersion(): FakeVersion {
    const now = new Date(this.now()).toISOString()
    if (!this.version) {
      this.version = { id: this.nextVersionId++, revision: 0, sessionId: this.sessionId, createdAt: now, updatedAt: now, noteCount: 0, groupCount: 0 }
      this.versions.push(this.version)
    }

    return Object.assign(this.version, { revision: this.revision, updatedAt: now })
  }

  private recordNote(id: string, kind: VersionChangeKind, before: NoteSnapshotData | null, after: NoteSnapshotData | null) {
    const version = this.touchVersion()
    let change = this.versionNotes.find(stored => stored.versionId === version.id && stored.noteId === id)
    if (!change) {
      change = { id: this.nextChangeId++, versionId: version.id, noteId: id, revision: 0, kind: "Unchanged", before }
      this.versionNotes.push(change)
    }

    this.setChange(change, kind, after, (a, b) => a.title === b.title && a.groupId === b.groupId && a.pinned === b.pinned && bodyOf(a) === bodyOf(b))
    if (change.before && change.after && bodyOf(change.before) === bodyOf(change.after)) {
      // Stored once
      Object.assign(change.after, { text: null, items: null })
    }

    version.noteCount = this.versionNotes.filter(stored => stored.versionId === version.id && stored.kind !== "Unchanged").length
  }

  private recordGroup(id: string, kind: VersionChangeKind, before: GroupSnapshotData | null, after: GroupSnapshotData | null) {
    const version = this.touchVersion()
    let change = this.versionGroups.find(stored => stored.versionId === version.id && stored.groupId === id)
    if (!change) {
      change = { id: this.nextChangeId++, versionId: version.id, groupId: id, revision: 0, kind: "Unchanged", before }
      this.versionGroups.push(change)
    }

    this.setChange(change, kind, after, (a, b) => a.name === b.name && a.hiddenFromHome === b.hiddenFromHome)
    version.groupCount = this.versionGroups.filter(stored => stored.versionId === version.id && stored.kind !== "Unchanged").length
  }

  private setChange<T>(change: { kind: VersionChangeKind, revision: number, before?: T | null, after?: T | null }, kind: VersionChangeKind, after: T | null, equal: (a: T, b: T) => boolean) {
    change.kind = kind === "Edited" && (change.kind === "Created" || change.kind === "Restored") ? change.kind : kind
    change.after = after
    change.revision = this.revision
    if (change.before && after && equal(change.before, after)) {
      change.kind = "Unchanged"
    }
  }
  // #endregion

  /**
   * Like `SyncService.PushDashboard`: no history, and items of notes and group pages the server doesn't have are dropped. Validation is left out.
   */
  private pushDashboard(change: DashboardChangeData, nextRevision: () => number): DashboardSyncResultData {
    const now = new Date().toISOString()
    const items = change.items.filter(item => this.notes.has(item.noteId) && (item.page === null || this.groups.has(item.page)))
    const existing = this.dashboards.get(change.id)
    if (!existing) {
      if (change.deleted) {
        return { id: change.id, status: "Applied" }
      }

      const dashboard: DashboardData = {
        id: change.id,
        name: change.name,
        sortKey: change.sortKey,
        columns: change.columns,
        rows: change.rows,
        items,
        revision: nextRevision(),
        createdAt: now,
        updatedAt: now,
        deleted: false
      }
      this.dashboards.set(dashboard.id, dashboard)
      return { id: change.id, status: "Applied", dashboard }
    }

    if (change.baseRevision !== existing.revision) {
      return { id: change.id, status: "Conflict", dashboard: existing }
    }

    if (change.deleted) {
      if (!existing.deleted) {
        Object.assign(existing, { deleted: true, name: "", items: [], revision: nextRevision(), updatedAt: now })
      }
    } else if (existing.deleted ||
      existing.name !== change.name ||
      existing.sortKey !== change.sortKey ||
      existing.columns !== change.columns ||
      existing.rows !== change.rows ||
      !layoutsEqual(existing.items, items)) {
      Object.assign(existing, { deleted: false, name: change.name, sortKey: change.sortKey, columns: change.columns, rows: change.rows, items, revision: nextRevision(), updatedAt: now })
    }

    return { id: change.id, status: "Applied", dashboard: existing }
  }

  private pushGroup(change: GroupChangeData, nextRevision: () => number, moved: Map<string, number>): GroupSyncResultData {
    const now = new Date().toISOString()
    const existing = this.groups.get(change.id)
    if (!existing) {
      if (change.deleted) {
        return { id: change.id, status: "Applied" }
      }

      const group: GroupData = {
        id: change.id,
        name: change.name,
        sortKey: change.sortKey,
        hiddenFromHome: change.hiddenFromHome,
        revision: nextRevision(),
        createdAt: now,
        updatedAt: now,
        deleted: false
      }
      this.groups.set(group.id, group)
      this.recordGroup(group.id, "Created", null, groupSnapshot(group))
      return { id: change.id, status: "Applied", group }
    }

    if (change.baseRevision !== existing.revision) {
      return { id: change.id, status: "Conflict", group: existing }
    }

    const before = existing.deleted ? null : groupSnapshot(existing)
    if (change.deleted) {
      if (!existing.deleted) {
        Object.assign(existing, { deleted: true, name: "", revision: nextRevision(), updatedAt: now })
        this.recordGroup(existing.id, "Deleted", before, null)
        for (const note of this.notes.values()) {
          if (!note.deleted && note.groupId === change.id) {
            const noteBefore = noteSnapshot(note)
            moved.set(note.id, note.revision)
            Object.assign(note, { groupId: null, revision: existing.revision })
            this.recordNote(note.id, "Edited", noteBefore, noteSnapshot(note))
          }
        }
      }
    } else if (existing.deleted || existing.name !== change.name || existing.sortKey !== change.sortKey || existing.hiddenFromHome !== change.hiddenFromHome) {
      const recorded = before === null || before.name !== change.name || before.hiddenFromHome !== change.hiddenFromHome
      Object.assign(existing, { deleted: false, name: change.name, sortKey: change.sortKey, hiddenFromHome: change.hiddenFromHome, revision: nextRevision(), updatedAt: now })
      if (recorded) {
        this.recordGroup(existing.id, before ? "Edited" : "Restored", before, groupSnapshot(existing))
      }
    }

    return { id: change.id, status: "Applied", group: existing }
  }

  private pushNote(change: NoteChangeData, nextRevision: () => number, moved: Map<string, number>): NoteSyncResultData {
    const error = change.deleted ? undefined : this.rejectNote?.(change)
    if (error) {
      return { id: change.id, status: "Rejected", error }
    }

    const now = new Date().toISOString()
    const group = change.groupId ? this.groups.get(change.groupId) : undefined
    const fields = {
      groupId: group && !group.deleted ? group.id : null,
      type: change.type,
      title: change.title,
      text: change.text ?? null,
      items: change.items ?? null,
      sortKey: change.sortKey,
      pinned: change.pinned
    }

    const existing = this.notes.get(change.id)
    if (!existing) {
      if (change.deleted) {
        return { id: change.id, status: "Applied" }
      }

      const note: NoteData = { id: change.id, ...fields, revision: nextRevision(), createdAt: now, updatedAt: now, deleted: false }
      this.notes.set(note.id, note)
      this.recordNote(note.id, "Created", null, noteSnapshot(note))
      return { id: change.id, status: "Applied", note }
    }

    // The delete of a shared note wins
    const wins = change.deleted && !existing.deleted && Boolean(existing.sharedBy ?? existing.sharing)
    if (change.baseRevision !== existing.revision && change.baseRevision !== moved.get(change.id) && !wins) {
      return { id: change.id, status: "Conflict", note: existing }
    }

    // Only the owner changes the content of a read-only note
    if (!change.deleted && existing.sharedBy && !existing.sharedBy.canEdit && !isSameContent(noteFields(change), noteFields(existing))) {
      return { id: change.id, status: "Conflict", note: existing }
    }

    const before = existing.deleted ? null : noteSnapshot(existing)
    if (change.deleted) {
      if (!existing.deleted) {
        Object.assign(existing, { deleted: true, groupId: null, title: "", text: null, items: null, sharedBy: null, sharing: null, revision: nextRevision(), updatedAt: now })
        this.recordNote(existing.id, "Deleted", before, null)
      }
    } else if (existing.deleted || JSON.stringify({ ...existing, ...fields }) !== JSON.stringify(existing)) {
      Object.assign(existing, fields, { deleted: false, revision: nextRevision(), updatedAt: now })
      const after = noteSnapshot(existing)
      if (!before || before.title !== after.title || before.groupId !== after.groupId || before.pinned !== after.pinned || bodyOf(before) !== bodyOf(after)) {
        this.recordNote(existing.id, before ? "Edited" : "Restored", before, after)
      }
    }

    return { id: change.id, status: "Applied", note: existing }
  }
}

type FakeVersion = VersionData & { sessionId: number }

function noteFields({ title, type, text, items }: NoteData | NoteChangeData) {
  return { title, type, text: text ?? null, items: items ?? null }
}

function noteSnapshot(note: NoteData): NoteSnapshotData {
  const { type, title, text, items, groupId, sortKey, pinned } = note
  return structuredClone({ type, title, text, items, groupId, sortKey, pinned })
}

function groupSnapshot({ name, hiddenFromHome, sortKey }: GroupData): GroupSnapshotData {
  return { name, hiddenFromHome, sortKey }
}

// Which entries are collapsed isn't a change
function bodyOf(note: NoteSnapshotData) {
  return JSON.stringify([note.type, note.text ?? null, note.items ?? null], (key, value: unknown) => key === "collapsed" ? undefined : value)
}

let nextSessionId = 1

/**
 * A device's connection to the fake server, with switches for network failures.
 */
export class FakeSyncClient implements SyncApi {
  // The session the server records in the history
  readonly sessionId = nextSessionId++
  offline = false
  // How often the notes were pulled
  pulls = 0
  // Fails the history pulls only
  historyOffline = false
  // Fails them after this many pages
  historyPages = Infinity
  // Applies the next push but loses its response
  loseNextResponse = false
  // Runs after the server applied a push, before the response arrives
  afterPush?: () => Promise<unknown>
  private readonly server: FakeSyncServer

  constructor(server: FakeSyncServer) {
    this.server = server
  }

  async pull(since: number): Promise<SyncPullResponse> {
    this.pulls++
    this.checkNetwork()
    return this.server.pull(since)
  }

  async push(request: SyncPushRequest): Promise<SyncPushResponse> {
    this.checkNetwork()
    const response = this.server.push(structuredClone(request), this.sessionId)
    await this.afterPush?.()

    if (this.loseNextResponse) {
      this.loseNextResponse = false
      throw new ApiError("Network Error")
    }

    return response
  }

  async history(query: HistoryQuery): Promise<HistoryPullResponse> {
    this.checkNetwork()
    if (this.historyOffline || this.historyPages <= 0) {
      throw new ApiError("Network Error")
    }

    this.historyPages--
    return this.server.history(query)
  }

  private checkNetwork() {
    if (this.offline) {
      throw new ApiError("Network Error")
    }
  }
}
