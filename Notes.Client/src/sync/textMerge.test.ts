import { describe, expect, it } from "vitest"
import { mergeText } from "./textMerge.ts"

describe("mergeText", () => {
  it.each([
    ["no change", "a\nb", "a\nb", "a\nb", "a\nb"],
    ["only local changed", "a\nb", "a\nB", "a\nb", "a\nB"],
    ["only the server changed", "a\nb", "a\nb", "A\nb", "A\nb"],
    ["the same change on both sides", "a\nb", "a\nB", "a\nB", "a\nB"],
    ["changes on separate lines", "a\nb\nc\nd", "A\nb\nc\nd", "a\nb\nc\nD", "A\nb\nc\nD"],
    ["additions at both ends", "a\nb", "x\na\nb", "a\nb\ny", "x\na\nb\ny"],
    ["a local deletion and a server edit elsewhere", "a\nb\nc\nd", "a\nc\nd", "a\nb\nc\nD", "a\nc\nD"],
    ["a trailing newline added on one side", "a\nb", "a\nb\n", "A\nb", "A\nb\n"],
    ["everything deleted locally", "a\nb", "", "a\nb", ""]
  ])("merges %s", (_, base, local, server, expected) => {
    expect(mergeText(base, local, server)).toBe(expected)
  })

  it.each([
    ["the same line changed differently", "a\nb\nc", "a\nX\nc", "a\nY\nc"],
    ["adjacent lines changed", "a\nb\nc", "A\nb\nc", "a\nB\nc"],
    ["different insertions at the same place", "a\nb", "a\nX\nb", "a\nY\nb"],
    ["different texts without a common base", "", "x", "y"]
  ])("can't merge %s", (_, base, local, server) => {
    expect(mergeText(base, local, server)).toBeUndefined()
  })
})
