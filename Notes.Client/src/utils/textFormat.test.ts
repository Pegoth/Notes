import { describe, expect, it } from "vitest"
import cases from "./textFormat.cases.json"
import { closingTag, findFormatPairs, FORMAT_COLORS, FORMAT_SIZES, type FormatRun, hasFormatting, isSeparatorLine, openingTag, parseFormatted } from "./textFormat.ts"

// The same file checks Notes.Droid's port (Notes.API.Tests/Droid/TextFormatTests.cs)
describe("textFormat.cases.json", () => {
  it("has the same colours and sizes", () => {
    expect(FORMAT_COLORS).toEqual(cases.colors)
    expect(FORMAT_SIZES).toEqual(cases.sizes)
  })

  it.each(cases.cases)("$name", ({ input, runs }) => {
    expect(parseFormatted(input)).toEqual(runs as FormatRun[])
  })
})

describe("findFormatPairs", () => {
  it("gives the tags' places, ordered by the opening tags", () => {
    const text = "${b}a${c:Red}b${/c}${/bold}"
    expect(findFormatPairs(text)).toEqual([
      { command: "bold", value: undefined, open: { start: 0, end: 4 }, close: { start: 19, end: 27 } },
      { command: "color", value: "red", open: { start: 5, end: 13 }, close: { start: 14, end: 19 } }
    ])
  })

  it("leaves out tags that don't pair up", () => {
    expect(findFormatPairs("${b}${i}x${/i}")).toEqual([
      { command: "italic", value: undefined, open: { start: 4, end: 8 }, close: { start: 9, end: 14 } }
    ])
  })
})

describe("separators", () => {
  it("are lines of three or more hyphens and nothing else", () => {
    expect(["---", "----------"].map(line => isSeparatorLine(line))).toEqual([true, true])
    expect(["", "--", " ---", "--- ", "-- -", "—", "---\n", "${b}---${/b}"].map(line => isSeparatorLine(line))).toEqual(Array.from({ length: 8 }, () => false))
  })

  it("make the text formatted", () => {
    expect(hasFormatting("a\n---")).toBe(true)
    expect(hasFormatting("${b}")).toBe(true)
    expect(hasFormatting("a -- b")).toBe(false)
  })
})

describe("openingTag and closingTag", () => {
  it("write the short spelling", () => {
    expect(openingTag("bold")).toBe("${b}")
    expect(openingTag("color", "red")).toBe("${c:red}")
    expect(openingTag("size", "2")).toBe("${s:2}")
    expect(openingTag("power")).toBe("${pow}")
    expect(closingTag("subscript")).toBe("${/sub}")
  })
})
