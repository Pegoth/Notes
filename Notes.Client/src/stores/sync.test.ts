import type { LiveUpdatesConnection } from "@/sync/liveUpdates.ts"
import Dexie from "dexie"
import { createPinia, setActivePinia } from "pinia"
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"
import { ApiError } from "@/services/apiError.ts"
import { FakeSyncServer } from "@/test/fakeSyncServer.ts"
import { useSyncStore } from "./sync.ts"

const userId = 8
const network = vi.hoisted(() => ({
  pull: undefined as ((since: number) => Promise<unknown>) | undefined,
  // The connections opened so far
  connections: [] as LiveUpdatesConnection[]
}))

vi.mock("@/services/api.ts", () => ({
  useApi: () => ({ syncApi: { pull: (since: number) => network.pull!(since) } })
}))
vi.mock("@/services/syncEvents.ts", () => ({
  openSyncEvents: (connection: LiveUpdatesConnection) => {
    network.connections.push(connection)
    return () => {}
  }
}))

const sleep = (ms: number) => new Promise(resolve => setTimeout(resolve, ms))
let server: FakeSyncServer
let store: ReturnType<typeof useSyncStore>

beforeEach(() => {
  setActivePinia(createPinia())
  vi.stubGlobal("localStorage", { getItem: () => null, setItem() {}, removeItem() {} })
  vi.stubGlobal("document", { addEventListener() {}, removeEventListener() {}, visibilityState: "visible" })
  vi.stubGlobal("addEventListener", () => {})
  vi.stubGlobal("removeEventListener", () => {})
  vi.stubGlobal("navigator", { onLine: true })

  server = new FakeSyncServer()
  network.pull = async since => server.pull(since)
  network.connections = []
  store = useSyncStore()
})

afterEach(async() => {
  store.stop()
  vi.unstubAllGlobals()
  await Dexie.delete(`notes-${userId}`)
})

describe("the shown status", () => {
  it("stays as it is during a short run, and shows a slow one", async() => {
    const shown: string[] = []
    store.$subscribe(() => shown.push(store.shownStatus), { flush: "sync" })
    await store.start(userId)
    expect(shown).not.toContain("syncing")

    let answer = () => {}
    network.pull = since => new Promise(resolve => {
      answer = () => resolve(server.pull(since))
    })
    server.revision++
    network.connections[0]!.onRevision(server.revision)
    await sleep(100)
    expect(store.status).toBe("syncing")
    expect(store.shownStatus).toBe("idle")

    await sleep(500)
    expect(store.shownStatus).toBe("syncing")

    answer()
    await vi.waitFor(() => expect(store.shownStatus).toBe("idle"))
  })

  it("shows a run at once that the user asked for", async() => {
    await store.start(userId)
    const run = store.syncNow()
    expect(store.shownStatus).toBe("syncing")
    await run
    expect(store.shownStatus).toBe("idle")
  })

  it("stays offline while a run tries again", async() => {
    await store.start(userId)
    network.pull = async() => {
      throw new ApiError("Network Error")
    }
    network.connections[0]!.onEnd()
    await vi.waitFor(() => expect(store.shownStatus).toBe("offline"))

    const shown: string[] = []
    store.$subscribe(() => shown.push(`${store.status}/${store.shownStatus}`), { flush: "sync" })
    network.pull = async since => server.pull(since)
    // The engine tries again after 2 seconds
    await vi.waitFor(() => expect(store.status).toBe("idle"), { timeout: 4000 })
    expect(shown).toContain("syncing/offline")
    expect(shown).not.toContain("syncing/idle")
  })
})

describe("the connection", () => {
  it("comes back at once when a run finds the server again", async() => {
    await store.start(userId)
    network.pull = async() => {
      throw new ApiError("Network Error")
    }
    network.connections[0]!.onEnd()
    await vi.waitFor(() => expect(store.status).toBe("offline"))
    expect(network.connections).toHaveLength(1)

    network.pull = async since => server.pull(since)
    await store.syncNow()
    expect(network.connections).toHaveLength(2)
  })

  it("isn't opened again by runs that never failed, such as behind a proxy that cuts it", async() => {
    await store.start(userId)
    network.connections[0]!.onEnd()
    await vi.waitFor(() => expect(store.status).toBe("idle"))
    await store.syncNow()
    expect(network.connections).toHaveLength(1)
  })
})
