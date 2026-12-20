import { computed } from "vue"
import { currentDatabase, MetaKeys } from "@/db/database.ts"
import { useLiveQuery } from "@/db/useLiveQuery.ts"

/**
 * When this device last synced; undefined before the first sync.
 */
export function useLastSyncAt() {
  const db = currentDatabase()
  const value = useLiveQuery(async() => (await db.meta.get(MetaKeys.lastSyncAt))?.value as string | undefined, undefined)
  return computed(() => value.value ? new Date(value.value) : undefined)
}
