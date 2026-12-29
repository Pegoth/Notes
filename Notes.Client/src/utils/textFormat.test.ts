import { describe, expect, it } from "vitest"
import { FILE_TYPES } from "./linkHost.ts"
import cases from "./textFormat.cases.json"
import { closingTag, findFormatPairs, findTables, FORMAT_COLORS, FORMAT_SIZES, type FormatRun, hasFormatting, hasTable, isSeparatorLine, openingTag, parseFormatted, toggleTick } from "./textFormat.ts"

// The same file checks Notes.Droid's port (Notes.API.Tests/Droid/TextFormatTests.cs)
describe("textFormat.cases.json", () => {
  it("has the same colours, sizes and file types", () => {
    expect(FORMAT_COLORS).toEqual(cases.colors)
    expect(FORMAT_SIZES).toEqual(cases.sizes)
    expect(FILE_TYPES).toEqual(cases.fileTypes)
  })

  it.each(cases.cases)("$name", ({ input, runs }) => {
    expect(parseFormatted(input)).toEqual(runs as FormatRun[])
  })

  it.each(cases.linkTexts)("a link to $link shows $text: $fits", ({ link, text, fits }) => {
    expect(parseFormatted(`\${l:${link}}${text}\${/l}`)).toEqual([fits ? { text, link } : { text: "", link, mismatch: true }])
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

describe("findTables", () => {
  it("gives the places of the tables, their rows and cells", () => {
    const text = "x\n ${table:rows}\nab | c\n---\n${/table}\ny"
    expect(hasTable(text)).toBe(true)
    expect(findTables(text)).toEqual([{
      start: 2,
      end: 37,
      options: { look: "rows", fit: false, wrap: false, sortable: false },
      source: {
        header: true,
        headerColumn: false,
        merges: [],
        aligns: [],
        ruler: { start: 24, end: 27 },
        rows: [{ start: 17, end: 23, line: false, cells: [{ start: 17, end: 19 }, { start: 22, end: 23 }] }]
      }
    }])
  })

  it("leaves the tables' tags out of the pairs", () => {
    expect(findFormatPairs("${table}\n${b}a${/b}\n${/table}").map(pair => pair.command)).toEqual(["bold"])
    expect(hasTable("${table}\n${/table}")).toBe(false)
  })
})

describe("toggleTick", () => {
  it("changes the box at the place", () => {
    expect(toggleTick("[ ] a [X] b", 0)).toBe("[x] a [X] b")
    expect(toggleTick("[ ] a [X] b", 6)).toBe("[ ] a [ ] b")
  })

  it("leaves the text alone when there is no box", () => {
    expect(toggleTick("[ ] a", 1)).toBe("[ ] a")
    expect(toggleTick("", 0)).toBe("")
  })
})

// A shared note's text may be made to be slow
describe("parseFormatted with 100 000 characters", () => {
  const fill = (part: string) => part.repeat(Math.ceil(100_000 / part.length))
  const parts = ["[ ]", String.raw`\[`, "[", "|", String.raw`\|`, "a|b\n", "---|", ":-", "---\n", " ", "${table}\n", "${/table}\n", "${table}\na|b\n${/table}\n", "${l:https://a.hu}a|b${/l}\n", "${b}[ ]", "${code}|${/code}|", "${calc:1}|", " ${table} "]
  it.each(parts)("is fast with %j", part => {
    const start = performance.now()
    parseFormatted(fill(part))
    parseFormatted(`\${table}\n${fill(part)}\n\${/table}`)
    expect(performance.now() - start).toBeLessThan(1000)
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

  it("and addresses do too", () => {
    expect(hasFormatting("see HTTP://a.hu")).toBe(true)
    expect(hasFormatting("see www.a.hu")).toBe(false)
  })

  it("and tick boxes, with or without a backslash", () => {
    expect(["[ ]", "[X]", String.raw`\[x\]`].map(text => hasFormatting(text))).toEqual([true, true, true])
    expect(hasFormatting("[y] []")).toBe(false)
  })
})

describe("openingTag and closingTag", () => {
  it("write the short spelling", () => {
    expect(openingTag("bold")).toBe("${b}")
    expect(openingTag("color", "red")).toBe("${c:red}")
    expect(openingTag("size", "2")).toBe("${s:2}")
    expect(openingTag("power")).toBe("${pow}")
    expect(openingTag("link", "https://a.hu")).toBe("${l:https://a.hu}")
    expect(closingTag("subscript")).toBe("${/sub}")
  })
})
