import { afterEach, describe, expect, it, vi } from "vitest"
import { toChecklistItems } from "@/utils/publicNote.ts"
import { getVisitorLanguage, getVisitorSettings } from "@/utils/visitor.ts"

describe("toChecklistItems", () => {
  it("gives every entry an id of its own and opens it", () => {
    const leaf = { text: "Same", checked: true, children: [] }
    const items = toChecklistItems([{ text: "A", checked: false, children: [leaf, leaf] }, leaf])

    expect(items.map(item => [item.id, item.text, item.checked, item.collapsed])).toEqual([["0", "A", false, false], ["1", "Same", true, false]])
    expect(items[0]!.children.map(item => item.id)).toEqual(["0.0", "0.1"])
  })
})

describe("getVisitorSettings", () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it.each([
    ["/public", { locale: "hu", theme: "dark" }],
    ["/Public/", { locale: "hu", theme: "dark" }],
    ["/", undefined],
    ["/share", undefined],
    ["/login", undefined]
  ])("follows the browser only on a public link's page: %s", (pathname, expected) => {
    vi.stubGlobal("location", { pathname })
    vi.stubGlobal("navigator", { languages: ["hu-HU"] })
    vi.stubGlobal("matchMedia", () => ({ matches: true }))

    expect(getVisitorSettings()).toEqual(expected)
  })
})

describe("getVisitorLanguage", () => {
  it.each([
    [["hu-HU", "en"], "hu"],
    [["de", "HU"], "hu"],
    [["en-GB", "hu"], "en"],
    [["de-DE", "fr"], "en"],
    [[], "en"]
  ])("%j → %s", (languages, expected) => {
    expect(getVisitorLanguage(languages)).toBe(expected)
  })
})
