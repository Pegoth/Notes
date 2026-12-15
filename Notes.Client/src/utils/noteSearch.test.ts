import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { allowedErrors, containsTerm, foldText, noteMatches, parseQuery, searchableText } from "./noteSearch.ts"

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
