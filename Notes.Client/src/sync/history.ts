import type { HistoryPullResponse } from "@/models/api.ts"
import { type HistoryRecord, MetaKeys, type NotesDatabase } from "@/db/database.ts"

/**
 * The ids of the cached versions the server no longer has. Mirrors the server's trim (`MaintenanceService.TrimHistory`): it keeps the versions
 * from `floor` up and each note's newest one below it, which the note's next change is compared with, unless that is the delete of a note that
 * is still deleted. Their age doesn't matter.
 * Only correct on a copy that is up to date, because a note's latest version must be the same on both sides.
 */
export function versionsToDrop(versions: readonly HistoryRecord[], floor: number): number[] {
  const drop: number[] = []
  for (const noteVersions of Map.groupBy(versions, version => version.noteId).values()) {
    const older = noteVersions.filter(version => version.id < floor).toSorted((a, b) => b.id - a.id)
    const stillDeleted = older[0]?.kind === "Deleted" && older.length === noteVersions.length
    drop.push(...older.slice(stillDeleted ? 0 : 1).map(version => version.id))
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
      await db.history.bulkDelete(versionsToDrop(await db.history.toArray(), response.floor))
    }

    await db.meta.bulkPut([
      { key: MetaKeys.historyCursor, value: response.cursor },
      { key: MetaKeys.historyMergeWithinMinutes, value: response.mergeWithinMinutes }
    ])
  })
}
