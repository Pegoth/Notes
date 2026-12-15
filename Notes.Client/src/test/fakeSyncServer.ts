import type {
  GroupChangeData,
  GroupData,
  GroupSyncResultData,
  NoteChangeData,
  NoteData,
  NoteSyncResultData,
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

  pull(since: number): SyncPullResponse {
    const full = since === 0 || since < this.purgedRevision || since > this.revision
    const rows = <T extends { revision: number, deleted: boolean }>(values: Iterable<T>) =>
      [...values].filter(row => full ? !row.deleted : row.revision > since).toSorted((a, b) => a.revision - b.revision)

    return structuredClone({ cursor: this.revision, full, groups: rows(this.groups.values()), notes: rows(this.notes.values()) })
  }

  push(request: SyncPushRequest): SyncPushResponse {
    this.pushes.push(structuredClone(request))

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
   * Deletes every tombstone, like the maintenance job, so older cursors get a full pull.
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
      return { id: change.id, status: "Applied", note }
    }

    if (change.baseRevision !== existing.revision && change.baseRevision !== moved.get(change.id)) {
      return { id: change.id, status: "Conflict", note: existing }
    }

    if (change.deleted) {
      if (!existing.deleted) {
        Object.assign(existing, { deleted: true, groupId: null, title: "", text: null, items: null, revision: nextRevision(), updatedAt: now })
      }
    } else if (existing.deleted || JSON.stringify({ ...existing, ...fields }) !== JSON.stringify(existing)) {
      Object.assign(existing, fields, { deleted: false, revision: nextRevision(), updatedAt: now })
    }

    return { id: change.id, status: "Applied", note: existing }
  }
}

/**
 * A device's connection to the fake server, with switches for network failures.
 */
export class FakeSyncClient implements SyncApi {
  offline = false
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
    const response = this.server.push(structuredClone(request))
    await this.afterPush?.()

    if (this.loseNextResponse) {
      this.loseNextResponse = false
      throw new ApiError("Network Error")
    }

    return response
  }

  private checkNetwork() {
    if (this.offline) {
      throw new ApiError("Network Error")
    }
  }
}
