import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"
import { LiveUpdates, type LiveUpdatesConnection } from "./liveUpdates.ts"

// There is no window here, so the page's events go through this
let page: EventTarget
let isWanted: boolean
let live: LiveUpdates
// Every connection opened so far, the last one being the current one
let connections: (LiveUpdatesConnection & { isClosed: boolean })[]
let revisions: number[]
let lost: number

const current = () => connections.at(-1)!
const isConnected = () => connections.length > 0 && !current().isClosed

function show(wanted: boolean) {
  isWanted = wanted
  page.dispatchEvent(new Event("visibilitychange"))
}

beforeEach(() => {
  vi.useFakeTimers()
  page = new EventTarget()
  vi.stubGlobal("document", page)
  vi.stubGlobal("addEventListener", page.addEventListener.bind(page))
  vi.stubGlobal("removeEventListener", page.removeEventListener.bind(page))

  isWanted = true
  connections = []
  revisions = []
  lost = 0
  live = new LiveUpdates({
    open: handlers => {
      const connection = { ...handlers, isClosed: false }
      connections.push(connection)
      return () => {
        connection.isClosed = true
      }
    },
    isWanted: () => isWanted,
    onRevision: revision => revisions.push(revision),
    onLost: () => lost++
  })
})

afterEach(() => {
  live.stop()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

describe("LiveUpdates", () => {
  it("connects and passes the revisions on until it is stopped", () => {
    live.start()
    current().onRevision(3)
    current().onRevision(4)
    expect(revisions).toEqual([3, 4])

    live.stop()
    expect(isConnected()).toBe(false)

    // Nothing connects it again
    show(true)
    page.dispatchEvent(new Event("online"))
    vi.advanceTimersByTime(600_000)
    expect(connections).toHaveLength(1)
    expect(lost).toBe(0)
  })

  it("is connected only while the page is visible and online", () => {
    isWanted = false
    live.start()
    expect(connections).toHaveLength(0)

    show(true)
    expect(isConnected()).toBe(true)

    show(false)
    expect(isConnected()).toBe(false)
    vi.advanceTimersByTime(600_000)
    expect(connections).toHaveLength(1)

    isWanted = true
    page.dispatchEvent(new Event("online"))
    expect(connections).toHaveLength(2)

    // Already connected
    show(true)
    expect(connections).toHaveLength(2)

    isWanted = false
    page.dispatchEvent(new Event("offline"))
    expect(isConnected()).toBe(false)
    // Leaving isn't losing the connection
    expect(lost).toBe(0)
  })

  it("syncs once per lost connection and waits longer after each", () => {
    live.start()
    const waits: number[] = []
    for (let i = 0; i < 10; i++) {
      current().onEnd()
      expect(isConnected()).toBe(false)
      expect(lost).toBe(i + 1)

      const count = connections.length
      let wait = 0
      while (connections.length === count) {
        vi.advanceTimersByTime(1000)
        wait++
      }

      waits.push(wait)
    }

    expect(waits).toEqual([2, 4, 8, 16, 32, 64, 128, 256, 300, 300])
  })

  it("starts from the shortest wait again after a connection that lasted, or when the page comes back", () => {
    live.start()
    for (let i = 0; i < 5; i++) {
      current().onEnd()
      vi.advanceTimersByTime(300_000 - 1)
    }

    // The last connection lives for a while
    current().onEnd()
    vi.advanceTimersByTime(300_000)
    for (let i = 0; i < 3; i++) {
      vi.advanceTimersByTime(25_000)
      current().onRevision(1)
    }

    let count = connections.length
    current().onEnd()
    vi.advanceTimersByTime(2000)
    expect(connections).toHaveLength(count + 1)

    current().onEnd()
    current().onEnd()
    count = connections.length
    show(true)
    expect(connections).toHaveLength(count + 1)
    current().onEnd()
    vi.advanceTimersByTime(2000)
    expect(connections).toHaveLength(count + 2)
  })

  it("takes a silent connection for a dead one", () => {
    live.start()
    vi.advanceTimersByTime(59_000)
    current().onRevision(1)
    vi.advanceTimersByTime(59_000)
    expect(isConnected()).toBe(true)

    vi.advanceTimersByTime(1000)
    expect(connections[0]!.isClosed).toBe(true)
    expect(lost).toBe(1)

    vi.advanceTimersByTime(2000)
    expect(connections).toHaveLength(2)
  })

  it("ignores what still comes from a connection that is over", () => {
    live.start()
    const [first] = connections
    first!.onEnd()
    first!.onEnd()
    first!.onRevision(9)
    expect(lost).toBe(1)
    expect(revisions).toEqual([])

    vi.advanceTimersByTime(2000)
    first!.onEnd()
    expect(isConnected()).toBe(true)
    expect(connections).toHaveLength(2)
  })

  it("doesn't wait any longer once the server is there again", () => {
    live.start()
    // Connected, so there is nothing to do
    live.retry()
    expect(connections).toHaveLength(1)

    for (let i = 0; i < 6; i++) {
      current().onEnd()
      vi.advanceTimersByTime(300_000 - 1)
    }

    current().onEnd()
    const count = connections.length
    live.retry()
    expect(connections).toHaveLength(count + 1)
    vi.advanceTimersByTime(59_000)
    expect(connections).toHaveLength(count + 1)

    // Not while the page is hidden
    show(false)
    live.retry()
    expect(connections).toHaveLength(count + 1)
  })
})
