import type { HistoryRecord } from "@/db/database.ts"
import type { SessionKind } from "@/models/api.ts"
import type { NoteFields } from "@/sync/merge.ts"
import { contentEqual, type NoteSnapshot } from "@/utils/noteDiff.ts"

/**
 * A dot of the timeline: one session's burst of versions across notes, the notes that were there before history, or the local edits not
 * synced yet.
 */
export interface HistoryPoint {
  // The id of the point's first version, or "unsynced"
  key: string
  kind: "change" | "imported" | "unsynced"
  // In id order; empty for the unsynced point
  versions: HistoryRecord[]
  sessionId: number | null
  sessionKind: SessionKind | null
  deviceName: string | null
  userAgent: string | null
  // When the burst started and ended (server times); null for the unsynced point
  start: string | null
  end: string | null
}

export type ChangeKind = "Created" | "Edited" | "Deleted" | "Restored" | "Imported"

/**
 * What a point did to one note.
 */
export interface NoteChange {
  noteId: string
  kind: ChangeKind
  // The note just before the point; null when it didn't exist, and for an edit or a restore when its older versions are no longer kept
  before: NoteSnapshot | null
  // The note right after the point; null when the point deleted it
  after: NoteSnapshot | null
  // The note's last version in the point (for a delete, the content it had), with its group, key and pin; null for unsynced edits
  version: HistoryRecord | null
}

export const UNSYNCED_KEY = "unsynced"

export function snapshotOf(source: NoteSnapshot): NoteSnapshot {
  return { type: source.type, title: source.title, text: source.text ?? null, items: source.items ?? null }
}

function newPoint(version: HistoryRecord): HistoryPoint {
  return {
    key: String(version.id),
    kind: version.kind === "Imported" ? "imported" : "change",
    versions: [version],
    sessionId: version.sessionId ?? null,
    sessionKind: version.sessionKind ?? null,
    deviceName: version.deviceName ?? null,
    userAgent: version.userAgent ?? null,
    start: version.createdAt,
    end: version.updatedAt
  }
}

/**
 * Groups the versions into the timeline's points, oldest first. Consecutive versions of one session form a point while each starts within
 * `mergeWithinMinutes` of the previous one's end (the server merges a note's versions by the same rule); consecutive imported versions form
 * one point.
 */
export function groupPoints(versions: readonly HistoryRecord[], mergeWithinMinutes: number): HistoryPoint[] {
  const window = mergeWithinMinutes * 60_000
  const points: HistoryPoint[] = []
  for (const version of versions.toSorted((a, b) => a.id - b.id)) {
    const point = points.at(-1)
    const previous = point?.versions.at(-1)
    const joins = point && previous && (point.kind === "imported"
      ? version.kind === "Imported"
      : version.kind !== "Imported" &&
        version.sessionId != null &&
        version.sessionId === point.sessionId &&
        Date.parse(version.createdAt) - Date.parse(previous.updatedAt) <= window)
    if (joins) {
      point.versions.push(version)
      if (version.updatedAt > point.end!) {
        point.end = version.updatedAt
      }
    } else {
      points.push(newPoint(version))
    }
  }

  return points
}

/**
 * Each note's versions in id order.
 */
export function versionsByNote(versions: readonly HistoryRecord[]): Map<string, HistoryRecord[]> {
  const result = new Map<string, HistoryRecord[]>()
  for (const version of versions.toSorted((a, b) => a.id - b.id)) {
    const list = result.get(version.noteId)
    if (list) {
      list.push(version)
    } else {
      result.set(version.noteId, [version])
    }
  }

  return result
}

/**
 * What the point changed, one entry a note, in the order the point first touched them.
 */
export function pointChanges(byNote: ReadonlyMap<string, readonly HistoryRecord[]>, point: HistoryPoint): NoteChange[] {
  const changes: NoteChange[] = []
  for (const [noteId, inPoint] of Map.groupBy(point.versions, version => version.noteId)) {
    const first = inPoint[0]!
    const last = inPoint.at(-1)!
    // A delete holds the content the note had, so it stands in for an older version that is gone
    const previous = byNote.get(noteId)?.findLast(version => version.id < first.id) ?? (first.kind === "Deleted" ? first : undefined)
    const existed = previous !== undefined && previous.kind !== "Deleted"
    if (last.kind === "Imported") {
      changes.push({ noteId, kind: "Imported", before: null, after: snapshotOf(last), version: last })
    } else if (last.kind === "Deleted") {
      // A deleted version holds the content the note had
      changes.push({ noteId, kind: "Deleted", before: snapshotOf(last), after: null, version: last })
    } else if (inPoint.some(version => version.kind === "Restored")) {
      // Brought back, maybe deleted in the same burst: compared with the content it had (a deleted version holds it)
      changes.push({ noteId, kind: "Restored", before: previous ? snapshotOf(previous) : null, after: snapshotOf(last), version: last })
    } else if (existed) {
      changes.push({ noteId, kind: "Edited", before: snapshotOf(previous), after: snapshotOf(last), version: last })
    } else {
      // An edit with nothing before it: the server keeps only so many versions, and the older ones are gone
      const kind = !previous && first.kind === "Edited" ? "Edited" : "Created"
      changes.push({ noteId, kind, before: null, after: snapshotOf(last), version: last })
    }
  }

  return changes
}

/**
 * The local edits the history doesn't have yet: dirty notes whose content differs from their latest version.
 */
export function unsyncedChanges(byNote: ReadonlyMap<string, readonly HistoryRecord[]>, notes: readonly (NoteFields & { id: string, dirty: 0 | 1 })[]): NoteChange[] {
  const changes: NoteChange[] = []
  for (const note of notes) {
    if (!note.dirty) {
      continue
    }

    const latest = byNote.get(note.id)?.at(-1)
    const existed = latest !== undefined && latest.kind !== "Deleted"
    if (note.deleted) {
      if (existed) {
        changes.push({ noteId: note.id, kind: "Deleted", before: snapshotOf(latest), after: null, version: null })
      }
    } else if (!latest) {
      changes.push({ noteId: note.id, kind: "Created", before: null, after: snapshotOf(note), version: null })
    } else if (!contentEqual(snapshotOf(latest), snapshotOf(note))) {
      changes.push({
        noteId: note.id,
        kind: existed ? "Edited" : "Restored",
        before: snapshotOf(latest),
        after: snapshotOf(note),
        version: null
      })
    }
  }

  return changes
}

/**
 * The point that stands for the local edits not synced yet.
 */
export function unsyncedPoint(): HistoryPoint {
  return {
    key: UNSYNCED_KEY,
    kind: "unsynced",
    versions: [],
    sessionId: null,
    sessionKind: null,
    deviceName: null,
    userAgent: null,
    start: null,
    end: null
  }
}
