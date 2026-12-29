import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { allowedErrors, containsTerm, findMatches, foldText, noteMatches, parseQuery, rangesWithin, searchableText, splitByRanges } from "./noteSearch.ts"

function entry(text: string, children: ChecklistItemData[] = [], collapsed = false): ChecklistItemData {
  return { id: text, text, checked: false, collapsed, children }
}

function textNote(title: string, text: string) {
  return { title, type: "Text" as const, text, items: null }
}

function checklist(title: string, items: ChecklistItemData[]) {
  return { title, type: "Checklist" as const, text: null, items }
}

describe("foldText and parseQuery", () => {
  it("drops accents and case", () => {
    expect(foldText("Bevásárlás ŐSZ Über")).toBe("bevasarlas osz uber")
    // Already decomposed, and a capital I with a dot
    expect(foldText("Cafe\u0301 İzmir")).toBe("cafe izmir")
  })

  it("splits the query into folded words", () => {
    expect(parseQuery("  Tej   KENYÉR\t")).toEqual(["tej", "kenyer"])
    expect(parseQuery(" ".repeat(3))).toEqual([])
  })
})

describe("containsTerm", () => {
  it.each([
    // Anywhere as typed, also inside a word
    ["shopping list", "list", true],
    ["checklist", "list", true],
    ["shopping list", "pping", true],
    // Short terms allow no errors
    ["shopping list", "lsit", false],
    ["shopping list", "lst", false],
    ["first", "list", false],
    // One error from five characters: missing, extra, wrong or swapped
    ["shopping list", "shoping", true],
    ["shopping list", "shopbing", true],
    ["shopping list", "hsopping", true],
    ["shopping list", "zhopping", true],
    ["shopping list", "shpoingl", false],
    // The start of a word, with errors
    ["shopping list", "shopin", true],
    ["shopping list", "lisst", true],
    ["shopping list", "lisxt", true],
    // Two errors from nine characters
    ["shopping list", "shoppping", true],
    ["shopping list", "shoppppping", false],
    ["shopping list", "shpopinglist", true],
    ["shopping list", "shopinglist", true],
    ["shopping list", "shopinglst", false],
    // Errors only from the start of a word, not inside one
    ["checklist", "lisst", false],
    // Beyond the limit
    ["hello world", "hxllx", false],
    ["notes", "nxtxs", false]
  ])("%s contains %s: %s", (text, term, expected) => {
    expect(containsTerm(text, term)).toBe(expected)
  })

  it("allows more errors in longer terms", () => {
    expect([1, 4, 5, 8, 9, 20].map(length => allowedErrors("x".repeat(length)))).toEqual([0, 0, 1, 1, 2, 2])
  })
})

describe("searchableText and noteMatches", () => {
  it("reads the title and the text without format tags or separators", () => {
    const note = textNote("Recipe", "${b}Flour${/b} and ${c:red}sugar${/c}\n---\n${code}\nlet x\n${/code}")
    expect(searchableText(note)).toBe("recipe\nflour and sugar\n\nlet x")
    expect(noteMatches(note, parseQuery("b"))).toBe(false)
    expect(noteMatches(note, parseQuery("---"))).toBe(false)
  })

  it("reads a slider's label without its tags, but not the results of calculations", () => {
    const note = textNote("", "${slider:x/1/5/10}${calc:x} ${b}Servings${/b}${/slider}\n${calc:200/5*x} g flour")
    expect(searchableText(note)).toBe("\n servings\n g flour")
  })

  it("reads a table's cells with spaces between them, a line per row", () => {
    const note = textNote("", "a\n${table}\nItem|Q${b}ty${/b}\n---\nTea \\| mint|2\n${/table}\nb")
    expect(searchableText(note)).toBe("\na\nitem qty\ntea | mint 2\nb")
  })

  it("reads every checklist entry, the children of collapsed ones too", () => {
    const note = checklist("Trip", [entry("Pack", [entry("${i}Passport${/i}")], true), entry("---"), entry("Tickets")])
    expect(searchableText(note)).toBe("trip\npack\npassport\n\ntickets")
  })

  it("needs every term, in the title or the content", () => {
    const note = textNote("Bevásárlás", "Tej, kenyér")
    expect(noteMatches(note, [])).toBe(true)
    expect(noteMatches(note, parseQuery("bevasarlas KENYER"))).toBe(true)
    expect(noteMatches(note, parseQuery("tej sajt"))).toBe(false)
    expect(noteMatches(note, parseQuery("bevasralas"))).toBe(true)
  })

  it("works the text out again for a changed record", () => {
    const note = textNote("Old", "")
    expect(noteMatches(note, ["old"])).toBe(true)
    expect(noteMatches({ ...note, title: "New" }, ["old"])).toBe(false)
  })
})

describe("findMatches", () => {
  // The matched parts of the text
  function matched(text: string, query: string) {
    return findMatches(text, parseQuery(query)).map(range => text.slice(range.start, range.end))
  }

  it("finds every place, as typed and inside words", () => {
    expect(matched("List, checklist and LIST", "list")).toEqual(["List", "list", "LIST"])
  })

  it("maps folded matches back over accents", () => {
    expect(matched("Tej, kenyér és sajt", "kenyer sajt")).toEqual(["kenyér", "sajt"])
    expect(matched("Cafe\u0301 au lait", "cafe")).toEqual(["Cafe\u0301"])
  })

  it("takes a match with typing errors to the end of its word", () => {
    expect(matched("Shopping list for Monday", "shopin")).toEqual(["Shopping"])
    expect(matched("Shopping list", "shopinglist")).toEqual(["Shopping list"])
  })

  it("joins overlapping and touching matches", () => {
    expect(findMatches("checklist", ["check", "list", "eckl"])).toEqual([{ start: 0, end: 9 }])
    expect(findMatches("aaaa", ["aa"])).toEqual([{ start: 0, end: 4 }])
  })

  it("finds nothing without terms or text", () => {
    expect(findMatches("text", [])).toEqual([])
    expect(findMatches("", ["text"])).toEqual([])
  })
})

describe("splitByRanges and rangesWithin", () => {
  it("cuts the text into pieces", () => {
    expect(splitByRanges("one two three", [{ start: 0, end: 3 }, { start: 8, end: 13 }])).toEqual([
      { text: "one", match: true },
      { text: " two ", match: false },
      { text: "three", match: true }
    ])
    expect(splitByRanges("plain", [])).toEqual([{ text: "plain", match: false }])
    expect(splitByRanges("", [])).toEqual([])
  })

  it("cuts the ranges to a part of the text", () => {
    const ranges = [{ start: 2, end: 6 }, { start: 8, end: 9 }, { start: 12, end: 14 }]
    expect(rangesWithin(ranges, 4, 10)).toEqual([{ start: 0, end: 2 }, { start: 4, end: 5 }])
    expect(rangesWithin(ranges, 6, 8)).toEqual([])
  })
})
