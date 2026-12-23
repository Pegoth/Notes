import Dexie from "dexie"
import { createPinia, setActivePinia } from "pinia"
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"
import { addNote, currentDatabase } from "@/db/database.ts"
import { alerts } from "@/services/alert.ts"
import { useSessionStore } from "@/stores/session.ts"
import { useSyncStore } from "@/stores/sync.ts"
import { FakeSyncServer } from "@/test/fakeSyncServer.ts"
import { ApiError } from "./apiError.ts"
import { confirmErase, eraseDevice } from "./erase.ts"

const userId = 7
const server = vi.hoisted(() => ({
  erased: false,
  offline: false,
  // What happened, in order
  log: [] as string[],
  pull: undefined as ((since: number) => unknown) | undefined
}))

// Like the interceptor of services/api.ts: a request of an erased device starts the erase, and fails
vi.mock("@/services/api.ts", async() => {
  const { ApiError: Failure } = await import("@/services/apiError.ts")
  const { useSessionStore: useSession } = await import("@/stores/session.ts")
  const request = async(since: number) => {
    await Promise.resolve()
    if (server.erased) {
      const { eraseDevice: start } = await import("./erase.ts")
      void start()
      throw new Failure("Erased", 401, "DeviceErased")
    }

    return server.pull!(since)
  }

  return {
    useApi: () => ({
      syncApi: { pull: request, push: request },
      authApi: {
        async erased() {
          server.log.push("confirm")
          if (server.offline) {
            throw new Failure("Offline")
          }
        }
      }
    }),
    async endSession() {
      server.log.push("login page")
      useSession().clear()
    }
  }
})

vi.mock("@/services/native.ts", () => ({
  async eraseNativeApp() {
    server.log.push("app")
  }
}))

vi.mock("@/services/syncEvents.ts", () => ({ openSyncEvents: () => () => {} }))

const stored = new Map<string, string>()

beforeEach(() => {
  setActivePinia(createPinia())
  stored.clear()
  vi.stubGlobal("localStorage", {
    getItem: (key: string) => stored.get(key) ?? null,
    setItem: (key: string, value: string) => stored.set(key, value),
    removeItem: (key: string) => stored.delete(key)
  })
  vi.stubGlobal("document", { addEventListener() {}, removeEventListener() {}, visibilityState: "visible" })
  vi.stubGlobal("addEventListener", () => {})
  vi.stubGlobal("removeEventListener", () => {})
  vi.stubGlobal("navigator", { onLine: true })

  const fake = new FakeSyncServer()
  Object.assign(server, { erased: false, offline: false, log: [], pull: (since: number) => fake.pull(since) })
  useSessionStore().set({ userId, userName: "admin", isAdmin: false, sessionId: 1, sessionKind: "Web" })
})

afterEach(async() => {
  useSyncStore().stop()
  alerts.value = []
  vi.unstubAllGlobals()
  await Dexie.delete(`notes-${userId}`)
})

describe("eraseDevice", () => {
  it("deletes the local data when a sync is told so, without waiting for itself", async() => {
    const syncStore = useSyncStore()
    expect(await syncStore.start(userId)).toBe(true)
    server.erased = true
    await addNote(currentDatabase(), { type: "Text", title: "Unsynced", text: "" })

    // The run fails, and the erase that it started waits for its end
    expect(await syncStore.syncNow()).toBe(false)
    await eraseDevice()

    expect(await Dexie.exists(`notes-${userId}`)).toBe(false)
    expect(useSessionStore().isLoggedIn).toBe(false)
    expect(server.log).toEqual(["login page", "confirm", "app"])
    expect(alerts.value).toHaveLength(1)
    expect(stored.size).toBe(0)
  })

  it("is one erase for requests that fail together", async() => {
    await useSyncStore().start(userId)
    await Promise.all([eraseDevice(), eraseDevice()])
    expect(server.log).toEqual(["login page", "confirm", "app"])
  })

  it("deletes the data also when the session's end closed it meanwhile", async() => {
    const syncStore = useSyncStore()
    await syncStore.start(userId)
    const erase = eraseDevice()
    syncStore.stop()
    await erase
    expect(await Dexie.exists(`notes-${userId}`)).toBe(false)
  })

  it("confirms later when the server can't be reached", async() => {
    await useSyncStore().start(userId)
    server.offline = true
    await eraseDevice()
    await confirmErase()
    expect(server.log).toEqual(["login page", "confirm", "app", "confirm"])

    server.offline = false
    await confirmErase()
    await confirmErase()
    expect(server.log).toEqual(["login page", "confirm", "app", "confirm", "confirm"])
  })

  it("confirms nothing on a device that wasn't erased", async() => {
    await confirmErase()
    expect(server.log).toEqual([])
  })
})

describe("notices", () => {
  const notice = { id: 1, kind: "NewLogin" as const, at: "2026-12-22T10:00:00Z", read: false }

  it("hides the ones answered here until their device logs in again", async() => {
    const fake = new FakeSyncServer()
    fake.notices = [notice, { ...notice, id: 2 }]
    server.pull = since => fake.pull(since)
    const syncStore = useSyncStore()
    const sessionStore = useSessionStore()
    await syncStore.start(userId)
    expect(syncStore.openNotices.map(n => n.id)).toEqual([1, 2])

    sessionStore.hideNotice(notice)
    await syncStore.syncNow()
    expect(syncStore.openNotices.map(n => n.id)).toEqual([2])

    fake.notices = [{ ...notice, at: "2026-12-22T11:00:00Z" }]
    await syncStore.syncNow()
    expect(syncStore.openNotices.map(n => n.id)).toEqual([1])
    expect(sessionStore.hiddenNotices).toEqual([])
  })

  it("shows the ones marked as read here as read, until their device logs in again", async() => {
    const fake = new FakeSyncServer()
    fake.notices = [notice, { ...notice, id: 2 }, { ...notice, id: 3, read: true }]
    server.pull = since => fake.pull(since)
    const syncStore = useSyncStore()
    const sessionStore = useSessionStore()
    await syncStore.start(userId)
    expect(syncStore.openNotices.map(n => n.read)).toEqual([false, false, true])

    // The server keeps the first one unread for the other devices
    sessionStore.markNoticesRead([fake.notices[0]!])
    await syncStore.syncNow()
    expect(syncStore.openNotices.map(n => n.read)).toEqual([true, false, true])

    fake.notices = [{ ...notice, at: "2026-12-22T11:00:00Z" }]
    await syncStore.syncNow()
    expect(syncStore.openNotices.map(n => n.read)).toEqual([false])
    expect(sessionStore.readNotices).toEqual([])
  })

  it("shows the last ones after a start without a connection", async() => {
    const fake = new FakeSyncServer()
    fake.notices = [notice]
    server.pull = since => fake.pull(since)
    const syncStore = useSyncStore()
    await syncStore.start(userId)
    syncStore.stop()
    expect(syncStore.openNotices).toEqual([])

    server.pull = () => Promise.reject(new ApiError("Offline"))
    await syncStore.start(userId)
    await vi.waitFor(() => expect(syncStore.openNotices.map(n => n.id)).toEqual([1]))
  })
})
