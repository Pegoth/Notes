import { afterEach, beforeEach, describe, expect, it, vi } from "vitest"
import { TickMoves } from "./tickMoves.ts"

// There is no window here, so the page's events go through this
let page: EventTarget & { visibilityState?: string }
let moved: string[]
let moves: TickMoves

function hide() {
  page.visibilityState = "hidden"
  page.dispatchEvent(new Event("visibilitychange"))
}

beforeEach(() => {
  vi.useFakeTimers()
  page = new EventTarget()
  page.visibilityState = "visible"
  vi.stubGlobal("document", page)
  moved = []
  moves = new TickMoves((noteId, entryIds) => moved.push(`${noteId}: ${entryIds.join(",")}`))
})

afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

describe("TickMoves", () => {
  it("moves an entry after the wait", () => {
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(1999)
    expect(moved).toEqual([])
    vi.advanceTimersByTime(1)
    expect(moved).toEqual(["note: A"])
  })

  it("leaves an entry alone that is toggled back in time", () => {
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(1500)
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(10_000)
    expect(moved).toEqual([])
  })

  it("moves an entry that is toggled back later", () => {
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(2000)
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(2000)
    expect(moved).toEqual(["note: A", "note: A"])
  })

  it("waits until no entry of the note is toggled any more, then moves them in that order", () => {
    moves.toggled("note", "B", 2000)
    vi.advanceTimersByTime(1500)
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(1500)
    moves.toggled("note", "C", 2000)
    moves.toggled("note", "A", 2000)
    vi.advanceTimersByTime(1999)
    expect(moved).toEqual([])
    vi.advanceTimersByTime(1)
    expect(moved).toEqual(["note: B,C"])
  })

  it("keeps the waits of two notes apart", () => {
    moves.toggled("first", "A", 2000)
    vi.advanceTimersByTime(1500)
    moves.toggled("second", "B", 2000)
    vi.advanceTimersByTime(500)
    expect(moved).toEqual(["first: A"])
    vi.advanceTimersByTime(1500)
    expect(moved).toEqual(["first: A", "second: B"])
  })

  it("moves everything at once when the page goes out of view", () => {
    moves.toggled("first", "A", 2000)
    moves.toggled("second", "B", 2000)
    hide()
    expect(moved).toEqual(["first: A", "second: B"])
    vi.advanceTimersByTime(10_000)
    expect(moved).toHaveLength(2)
  })

  it("forgets what waits when the data is closed", () => {
    moves.toggled("note", "A", 2000)
    moves.clear()
    hide()
    vi.advanceTimersByTime(10_000)
    expect(moved).toEqual([])
  })
})
