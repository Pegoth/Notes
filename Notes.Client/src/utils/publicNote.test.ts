import { describe, expect, it } from "vitest"
import { toChecklistItems } from "@/utils/publicNote.ts"
import { getVisitorLanguage } from "@/utils/visitor.ts"

describe("toChecklistItems", () => {
  it("gives every entry an id of its own and opens it", () => {
    const leaf = { text: "Same", checked: true, children: [] }
    const items = toChecklistItems([{ text: "A", checked: false, children: [leaf, leaf] }, leaf])

    expect(items.map(item => [item.id, item.text, item.checked, item.collapsed])).toEqual([["0", "A", false, false], ["1", "Same", true, false]])
    expect(items[0]!.children.map(item => item.id)).toEqual(["0.0", "0.1"])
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
