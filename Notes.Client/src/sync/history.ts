import type { HistoryPullResponse } from "@/models/api.ts"
import { MetaKeys, type NotesDatabase } from "@/db/database.ts"

/**
 * What to ask the server for: what was written to the history since a cursor (0 for none), or the versions older than one.
 */
export type HistoryQuery = { since: number } | { before: number }

/**
 * Stores one page of a history pull, in one transaction. A full page, the newest of the whole history, replaces the copy; the pages of older versions then
 * continue from it.
 */
export async function applyHistoryPage(db: NotesDatabase, query: HistoryQuery, response: HistoryPullResponse) {
  await db.transaction("rw", db.versions, db.versionNotes, db.versionGroups, db.meta, async() => {
    if (response.full) {
      await Promise.all([db.versions.clear(), db.versionNotes.clear(), db.versionGroups.clear()])
    }

    await db.versions.bulkPut(response.versions)
    await db.versionNotes.bulkPut(response.notes)
    await db.versionGroups.bulkPut(response.groups)

    // What the server's cleanup deleted
    await db.versions.where("id").below(response.floor).delete()
    await db.versionNotes.where("versionId").below(response.floor).delete()
    await db.versionGroups.where("versionId").below(response.floor).delete()

    if (response.full || "before" in query) {
      // Newest first, so the last one is where the next page starts
      await db.meta.put({ key: MetaKeys.historyOldest, value: response.more ? response.versions.at(-1)?.id ?? null : null })
    }

    if (response.cursor != null) {
      await db.meta.put({ key: MetaKeys.historyCursor, value: response.cursor })
    }
  })
}

/**
 * Brings the local copy of the history up to date: first what is new, then the older versions that are still missing.
 * @param maxPages The rest comes with the next call, which continues where this one stopped.
 */
export async function pullHistory(db: NotesDatabase, pull: (query: HistoryQuery) => Promise<HistoryPullResponse>, maxPages: number) {
  let upToDate = false
  for (let page = 0; page < maxPages; page++) {
    let query: HistoryQuery
    if (upToDate) {
      const before = (await db.meta.get(MetaKeys.historyOldest))?.value
      if (typeof before !== "number") {
        return
      }

      query = { before }
    } else {
      query = { since: Number((await db.meta.get(MetaKeys.historyCursor))?.value ?? 0) }
    }

    const response = await pull(query)
    await applyHistoryPage(db, query, response)
    upToDate ||= response.full || !response.more
  }
}
