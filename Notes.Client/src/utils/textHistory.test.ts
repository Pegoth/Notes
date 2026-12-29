import { describe, expect, it } from "vitest"
import { createTextHistory } from "@/utils/textHistory.ts"

const at = (start: number, end = start) => ({ start, end })

describe("createTextHistory", () => {
  it("takes steps back and makes them again, with their selections", () => {
    const history = createTextHistory()
    history.record("a", "ab", at(1), at(2))
    history.record("ab", "b", at(0, 1), at(0))
    expect(history.canRedo.value).toBe(false)
    expect(history.undo("b")).toEqual({ text: "ab", selection: at(0, 1) })
    expect(history.undo("ab")).toEqual({ text: "a", selection: at(1) })
    expect(history.canUndo.value).toBe(false)
    expect(history.undo("a")).toBeUndefined()
    expect(history.redo("a")).toEqual({ text: "ab", selection: at(2) })
    expect(history.redo("ab")).toEqual({ text: "b", selection: at(0) })
  })

  it("forgets what could be redone after a new change", () => {
    const history = createTextHistory()
    history.record("a", "ab", at(1), at(2))
    history.undo("ab")
    history.record("a", "ac", at(1), at(2))
    expect(history.canRedo.value).toBe(false)
  })

  it("makes typing one step, until a pause, another place or a new word in a long one", () => {
    const history = createTextHistory()
    history.record("", "a", at(0), at(1), "type", 0)
    history.record("a", "ab", at(1), at(2), "type", 500)
    history.record("ab", "abc", at(2), at(3), "type", 2000)
    history.record("abc", "abcd", at(3), at(4), "cell", 2100)
    expect(history.undo("abcd")!.text).toBe("abc")
    expect(history.undo("abc")!.text).toBe("ab")
    expect(history.undo("ab")).toEqual({ text: "", selection: at(0) })

    let text = ""
    for (const char of "a longer text with several words in it, typed without a pause") {
      history.record(text, text + char, at(text.length), at(text.length + 1), "type", 5000)
      text += char
    }
    expect(history.undo(text)!.text).toBe("a longer text with several words ")
  })

  it("keeps what another device changed meanwhile", () => {
    const history = createTextHistory()
    history.record("one\ntwo", "one\ntwo three", at(7), at(13))
    expect(history.undo("zero\none\ntwo three")).toEqual({ text: "zero\none\ntwo", selection: at(12) })
    expect(history.redo("zero\none\ntwo")).toEqual({ text: "zero\none\ntwo three", selection: at(18) })
  })

  it("doesn't grow without end", () => {
    const history = createTextHistory()
    const long = "x".repeat(1_000_000)
    for (let i = 0; i < 50; i++) {
      history.record(long + i, long + (i + 1), at(0), at(0))
    }

    let steps = 0
    for (let text = long + 50; history.canUndo.value; steps++) {
      text = history.undo(text)!.text
    }
    expect(steps).toBeLessThan(10)
    expect(steps).toBeGreaterThan(2)
  })
})
