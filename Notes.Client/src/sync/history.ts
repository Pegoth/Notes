import type { HistoryPullResponse } from "@/models/api.ts"
import { type HistoryRecord, MetaKeys, type NotesDatabase } from "@/db/database.ts"

/**
 * The ids of the cached versions the server no longer has. Mirrors the server: a trim keeps the versions from `floor` up and each note's
 * latest one, and a purged tombstone takes its note's history (its latest version is the delete, at or below `purgedRevision`).
 * Only correct on a copy that is up to date, because "latest" must mean the same on both sides.
 */
export function versionsToDrop(versions: readonly HistoryRecord[], floor: number, purgedRevision: number): number[] {
  const drop: number[] = []
  for (const noteVersions of Map.groupBy(versions, version => version.noteId).values()) {
    const latest = noteVersions.reduce((a, b) => a.id > b.id ? a : b)
    const purged = latest.kind === "Deleted" && latest.revision <= purgedRevision
    for (const version of noteVersions) {
      if (purged || (version.id < floor && version !== latest)) {
        drop.push(version.id)
      }
    }
  }

  return drop
}

/**
 * Stores one page of a history pull, in one transaction: a full pull replaces the copy, and the last page drops what the server dropped.
 */
export async function applyHistoryPage(db: NotesDatabase, response: HistoryPullResponse) {
  await db.transaction("rw", db.history, db.meta, async() => {
    if (response.full) {
      await db.history.clear()
    }

    await db.history.bulkPut(response.versions)
    if (!response.more) {
      await db.history.bulkDelete(versionsToDrop(await db.history.toArray(), response.floor, response.purgedRevision))
    }

    await db.meta.bulkPut([
      { key: MetaKeys.historyCursor, value: response.cursor },
      { key: MetaKeys.historyMergeWithinMinutes, value: response.mergeWithinMinutes }
    ])
  })
}
