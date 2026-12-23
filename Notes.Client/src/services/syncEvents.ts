import type { SyncEventData } from "@/models/api.ts"
import type { LiveUpdatesConnection } from "@/sync/liveUpdates.ts"

/**
 * Opens the connection over which the server tells an open page about changes (server-sent events). The browser would connect again by itself, but it never
 * says why a connection failed, so it is closed for good at the first failure (`LiveUpdates` goes on from there).
 * @returns Closes the connection.
 */
export function openSyncEvents({ onRevision, onEnd }: LiveUpdatesConnection): () => void {
  const source = new EventSource("/api/Sync/Events")
  source.addEventListener("message", event => onRevision((JSON.parse(event.data as string) as SyncEventData).revision))
  source.addEventListener("error", onEnd)
  return () => source.close()
}
