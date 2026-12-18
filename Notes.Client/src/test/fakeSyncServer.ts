import type {
  GroupChangeData,
  GroupData,
  GroupSyncResultData,
  HistoryPullResponse,
  NoteChangeData,
  NoteData,
  NoteSyncResultData,
  NoteVersionData,
  NoteVersionKind,
  SyncPullResponse,
  SyncPushRequest,
  SyncPushResponse
} from "@/models/api.ts"
import type { SyncApi } from "@/sync/engine.ts"
import { ApiError } from "@/services/apiError.ts"

/**
 * An in-memory server with the server's sync rules (ARCHITECTURE.md), for the engine tests. Validation is left to `rejectNote`.
 */
export class FakeSyncServer {
  revision = 0
  purgedRevision = 0
  readonly groups = new Map<string, GroupData>()
  readonly notes = new Map<string, NoteData>()
  // Every push received, in order
  readonly pushes: SyncPushRequest[] = []
  // Returns an error code to reject a note change
  rejectNote?: (change: NoteChangeData) => string | undefined
  // The note history, like the server keeps it (HistoryService, SyncService.Record)
  readonly versions: NoteVersionData[] = []
  historyFloor = 0
  mergeWithinMinutes = 10
  historyPageSize = 200
  private nextVersionId = 1
  // The session of the push being applied
  private sessionId = 1

  // The clock of the history merge window
  now = () => Date.now()

  pull(since: number): SyncPullResponse {
    const full = since === 0 || since < this.purgedRevision || since > this.revision
    const rows = <T extends { revision: number, deleted: boolean }>(values: Iterable<T>) =>
      [...values].filter(row => full ? !row.deleted : row.revision > since).toSorted((a, b) => a.revision - b.revision)

    return structuredClone({ cursor: this.revision, full, groups: rows(this.groups.values()), notes: rows(this.notes.values()) })
  }

  push(request: SyncPushRequest, sessionId = 1): SyncPushResponse {
    this.pushes.push(structuredClone(request))
    this.sessionId = sessionId

    // One new revision per push, and only when something is applied
    let newRevision: number | undefined
    const nextRevision = () => newRevision ??= ++this.revision
    // Notes moved out of a deleted group in this push, with their revision before the move
    const moved = new Map<string, number>()

    const groups = request.groups.map(change => this.pushGroup(change, nextRevision, moved))
    const notes = request.notes.map(change => this.pushNote(change, nextRevision, moved))
    return structuredClone({ groups, notes })
  }

  /**
   * Deletes every tombstone, like the maintenance job, so older cursors get a full pull. A purged note takes its history.
   */
  purge() {
    for (const rows of [this.groups, this.notes] as Map<string, { revision: number, deleted: boolean }>[]) {
      for (const [id, row] of rows) {
        if (row.deleted) {
          this.purgedRevision = Math.max(this.purgedRevision, row.revision)
          rows.delete(id)
        }
      }
    }

    this.removeVersions(version => !this.notes.has(version.noteId))
  }

  /**
   * The history pull: whole revisions after `since`, at most `historyPageSize` versions a page.
   */
  history(since: number): HistoryPullResponse {
    const full = since === 0 || since > this.revision
    const rows = this.versions.filter(version => version.revision > (full ? 0 : since)).toSorted((a, b) => a.revision - b.revision || a.id - b.id)
    let count = rows.length
    if (count > this.historyPageSize) {
      const cut = rows[this.historyPageSize]!.revision
      count = rows.findIndex(version => version.revision === cut)
    }

    const page = rows.slice(0, count)
    const more = count < rows.length
    return structuredClone({
      cursor: more ? page.at(-1)!.revision : this.revision,
      full,
      more,
      floor: this.historyFloor,
      purgedRevision: this.purgedRevision,
      mergeWithinMinutes: this.mergeWithinMinutes,
      versions: page
    })
  }

  /**
   * Keeps the newest `keep` versions and each note's latest, like the maintenance job.
   */
  trimHistory(keep: number) {
    const ids = this.versions.map(version => version.id).toSorted((a, b) => b - a)
    if (ids.length <= keep) {
      return
    }

    const floor = ids[keep - 1]!
    const latest = new Map<string, number>()
    for (const version of this.versions) {
      latest.set(version.noteId, Math.max(latest.get(version.noteId) ?? 0, version.id))
    }

    this.removeVersions(version => version.id < floor && latest.get(version.noteId) !== version.id)
    this.historyFloor = Math.max(this.historyFloor, floor)
  }

  private removeVersions(predicate: (version: NoteVersionData) => boolean) {
    for (let i = this.versions.length - 1; i >= 0; i--) {
      if (predicate(this.versions[i]!)) {
        this.versions.splice(i, 1)
      }
    }
  }

  private record(note: NoteData, kind: NoteVersionKind, content: NoteData = note) {
    const now = this.now()
    const latest = this.versions.findLast(version => version.noteId === note.id)
    const merge = kind === "Edited" &&
      latest !== undefined &&
      ["Created", "Edited", "Restored"].includes(latest.kind) &&
      latest.sessionId === this.sessionId &&
      this.mergeWithinMinutes > 0 &&
      now - Date.parse(latest.updatedAt) <= this.mergeWithinMinutes * 60_000
    const version: NoteVersionData = merge
      ? latest
      : { id: this.nextVersionId++, noteId: note.id, revision: 0, kind, sessionId: this.sessionId, createdAt: new Date(now).toISOString(), updatedAt: "", type: note.type, title: "", sortKey: "", pinned: false }
    Object.assign(version, {
      revision: note.revision,
      updatedAt: new Date(now).toISOString(),
      type: content.type,
      title: content.title,
      text: content.text ?? null,
      items: structuredClone(content.items ?? null),
      groupId: content.groupId ?? null,
      sortKey: content.sortKey,
      pinned: content.pinned
    })
    if (!merge) {
      this.versions.push(version)
    }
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
      return { id: change.id, status: "Applied", group }
    }

    if (change.baseRevision !== existing.revision) {
      return { id: change.id, status: "Conflict", group: existing }
    }

    if (change.deleted) {
      if (!existing.deleted) {
        Object.assign(existing, { deleted: true, name: "", revision: nextRevision(), updatedAt: now })
        for (const note of this.notes.values()) {
          if (!note.deleted && note.groupId === change.id) {
            moved.set(note.id, note.revision)
            Object.assign(note, { groupId: null, revision: existing.revision })
          }
        }
      }
    } else if (existing.deleted || existing.name !== change.name || existing.sortKey !== change.sortKey || existing.hiddenFromHome !== change.hiddenFromHome) {
      Object.assign(existing, { deleted: false, name: change.name, sortKey: change.sortKey, hiddenFromHome: change.hiddenFromHome, revision: nextRevision(), updatedAt: now })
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
      this.record(note, "Created")
      return { id: change.id, status: "Applied", note }
    }

    if (change.baseRevision !== existing.revision && change.baseRevision !== moved.get(change.id)) {
      return { id: change.id, status: "Conflict", note: existing }
    }

    if (change.deleted) {
      if (!existing.deleted) {
        const before = structuredClone(existing)
        Object.assign(existing, { deleted: true, groupId: null, title: "", text: null, items: null, revision: nextRevision(), updatedAt: now })
        this.record(existing, "Deleted", before)
      }
    } else if (existing.deleted || JSON.stringify({ ...existing, ...fields }) !== JSON.stringify(existing)) {
      const restored = existing.deleted
      const contentChanged = contentOf(existing) !== contentOf({ ...existing, ...fields })
      Object.assign(existing, fields, { deleted: false, revision: nextRevision(), updatedAt: now })
      if (restored || contentChanged) {
        this.record(existing, restored ? "Restored" : "Edited")
      }
    }

    return { id: change.id, status: "Applied", note: existing }
  }
}

/**
 * What a note version holds: placement and collapsing aren't content.
 */
function contentOf(note: Pick<NoteData, "type" | "title" | "text" | "items">) {
  return JSON.stringify([note.type, note.title, note.text ?? null, note.items ?? null], (key, value: unknown) => key === "collapsed" ? undefined : value)
}

let nextSessionId = 1

/**
 * A device's connection to the fake server, with switches for network failures.
 */
export class FakeSyncClient implements SyncApi {
  // The session the server records in the history
  readonly sessionId = nextSessionId++
  offline = false
  // Fails the history pulls only
  historyOffline = false
  // Applies the next push but loses its response
  loseNextResponse = false
  // Runs after the server applied a push, before the response arrives
  afterPush?: () => Promise<unknown>
  private readonly server: FakeSyncServer

  constructor(server: FakeSyncServer) {
    this.server = server
  }

  async pull(since: number): Promise<SyncPullResponse> {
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

  async history(since: number): Promise<HistoryPullResponse> {
    this.checkNetwork()
    if (this.historyOffline) {
      throw new ApiError("Network Error")
    }

    return this.server.history(since)
  }

  private checkNetwork() {
    if (this.offline) {
      throw new ApiError("Network Error")
    }
  }
}
