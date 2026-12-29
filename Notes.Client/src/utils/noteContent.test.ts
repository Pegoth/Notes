import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { checklistToText, countVisible, flattenVisible, MAX_CHECKLIST_ITEMS, MAX_ITEM_TEXT_LENGTH, textToChecklist } from "./checklistTree.ts"
import { convertContent, isNoteEmpty, MAX_TEXT_LENGTH } from "./noteContent.ts"
import { findTables } from "./textFormat.ts"

function entry(text: string, children: ChecklistItemData[] = [], flags: { checked?: boolean, collapsed?: boolean } = {}): ChecklistItemData {
  return { id: text, text, checked: flags.checked ?? false, collapsed: flags.collapsed ?? false, children }
}

// Ids made in order, so results can be compared
function idMaker() {
  let next = 0
  return () => `id${++next}`
}

// The tree without ids, to compare conversions
function shape(items: ChecklistItemData[]): unknown {
  return items.map(item => ({ text: item.text, checked: item.checked, children: shape(item.children) }))
}

describe("checklistToText and textToChecklist", () => {
  const tree = [
    entry("Shop", [entry("Milk", [], { checked: true }), entry("Bread", [entry("Rye")])]),
    entry("", []),
    entry("Call  mum", [], { checked: true })
  ]

  it("writes one line per entry with indentation and markers", () => {
    expect(checklistToText(tree)).toBe("[ ] Shop\n  [x] Milk\n  [ ] Bread\n    [ ] Rye\n[ ] \n[x] Call  mum")
  })

  it("reads back the same tree", () => {
    expect(shape(textToChecklist(checklistToText(tree), idMaker())!)).toEqual(shape(tree))
  })

  it("adds markers to the lines of a text note and keeps the rest", () => {
    expect(checklistToText(textToChecklist("a\n  b\n    [x] c\n\nd ", idMaker())!)).toBe("[ ] a\n  [ ] b\n    [x] c\n[ ] \n[ ] d ")
  })

  it("reads back what it wrote unchanged", () => {
    const text = checklistToText(tree)
    expect(checklistToText(textToChecklist(text, idMaker())!)).toBe(text)
  })

  it("writes the further lines of an entry under its text and reads them back as one entry", () => {
    const multiLine = [entry("A", [entry("B\nD")]), entry("C")]
    expect(checklistToText(multiLine)).toBe("[ ] A\n  [ ] B\n      D\n[ ] C")
    expect(shape(textToChecklist(checklistToText(multiLine), idMaker())!)).toEqual(shape(multiLine))
  })

  it.each([
    ["an empty middle line", "x\n\ny"],
    ["a line that starts with a marker", "x\n[ ] y\n[x] z"],
    ["a line that starts with spaces", "x\n   y"],
    ["a trailing empty line", "x\n"],
    ["text that starts with a marker", "[x] foo"]
  ])("keeps %s in an entry's text", (_, text) => {
    const items = [entry("root", [entry(text), entry(text, [], { checked: true })])]
    expect(shape(textToChecklist(checklistToText(items), idMaker())!)).toEqual(shape(items))
  })

  it("reads text without markers, as older versions wrote it, as before", () => {
    expect(shape(textToChecklist("A\n  [x] B\n  C\nMilk\nBread\n  Rye", idMaker())!))
      .toEqual(shape([entry("A", [entry("B", [], { checked: true }), entry("C")]), entry("Milk"), entry("Bread", [entry("Rye")])]))
  })

  it("continues an entry with a line indented 4 spaces past it", () => {
    expect(shape(textToChecklist("[x] a\n    b\n  c\n      d", idMaker())!))
      .toEqual(shape([entry("a\nb", [entry("c\nd")], { checked: true })]))
  })

  it("gives new ids and no collapsed flags", () => {
    const items = textToChecklist("a\n  b", idMaker())!
    expect(items[0]).toEqual({ id: "id1", text: "a", checked: false, collapsed: false, children: [{ id: "id2", text: "b", checked: false, collapsed: false, children: [] }] })
  })

  it("indents at most one level deeper than the line before, keeping the extra spaces in the text", () => {
    expect(shape(textToChecklist("      a\n      b", idMaker())!)).toEqual(shape([entry("      a", [entry("    b")])]))
  })

  it("keeps an odd space in the text", () => {
    expect(shape(textToChecklist("a\n   b", idMaker())!)).toEqual(shape([entry("a", [entry(" b")])]))
  })

  it("stops at 8 levels", () => {
    const text = Array.from({ length: 10 }, (_, i) => "  ".repeat(i) + i).join("\n")
    let items = textToChecklist(text, idMaker())!
    let depth = 0
    while (items.length > 0) {
      depth++
      items = items.at(-1)!.children
    }
    expect(depth).toBe(8)
  })

  it("turns empty text into an empty checklist", () => {
    expect(textToChecklist("", idMaker())).toEqual([])
  })

  it("refuses text beyond the checklist limits", () => {
    expect(textToChecklist(Array.from({ length: MAX_CHECKLIST_ITEMS + 1 }, () => "x").join("\n"), idMaker())).toBeNull()
    expect(textToChecklist("x".repeat(MAX_ITEM_TEXT_LENGTH + 1), idMaker())).toBeNull()
    expect(textToChecklist("x".repeat(MAX_ITEM_TEXT_LENGTH), idMaker())).toHaveLength(1)
  })

  it("counts entries, not lines, and checks an entry's text with its further lines", () => {
    expect(textToChecklist(Array.from({ length: MAX_CHECKLIST_ITEMS }, () => "[ ] x\n    y").join("\n"), idMaker())).toHaveLength(MAX_CHECKLIST_ITEMS)
    const half = "x".repeat(MAX_ITEM_TEXT_LENGTH / 2)
    expect(textToChecklist(`${half}\n    ${half}`, idMaker())).toBeNull()
    expect(textToChecklist(`${half}\n    ${half.slice(1)}`, idMaker())).toHaveLength(1)
  })
})

describe("textToChecklist with text formats", () => {
  function texts(items: ChecklistItemData[]): string[] {
    return items.flatMap(item => [item.text, ...texts(item.children)])
  }

  it("closes a format at the end of each entry and opens it again in the next", () => {
    expect(texts(textToChecklist("${c:red}a\n  [x] b${/c} c", idMaker())!)).toEqual(["${c:red}a${/c}", "${c:red}b${/c} c"])
  })

  it("keeps the spelling of the tags and closes them in reverse order", () => {
    expect(texts(textToChecklist("${color=red}${B}a\nb${/bold}${/c}", idMaker())!))
      .toEqual(["${color=red}${B}a${/bold}${/c}", "${color=red}${B}b${/bold}${/c}"])
  })

  it("keeps a format across the further lines of one entry", () => {
    expect(texts(textToChecklist("${b}a\n    b\nc${/b}", idMaker())!)).toEqual(["${b}a\nb${/b}", "${b}c${/b}"])
  })

  it("leaves entries without text alone", () => {
    expect(texts(textToChecklist("${i}a\n\nb${/i}", idMaker())!)).toEqual(["${i}a${/i}", "", "${i}b${/i}"])
  })

  it("leaves separators alone, so they stay separators", () => {
    expect(texts(textToChecklist("${i}a\n---\n[ ] -----\nb${/i}", idMaker())!)).toEqual(["${i}a${/i}", "---", "-----", "${i}b${/i}"])
  })

  it("leaves tags that don't pair up and formats within one line alone", () => {
    expect(texts(textToChecklist("${b}a\n${i}b${/i}\nc${/u}", idMaker())!)).toEqual(["${b}a", "${i}b${/i}", "c${/u}"])
  })

  it("reads back an entry's balanced tags unchanged", () => {
    const items = [entry("${c:red}a${/c}", [entry("${c:red}b${/c} c")])]
    expect(shape(textToChecklist(checklistToText(items), idMaker())!)).toEqual(shape(items))
  })

  it("keeps the lines of code in one entry, as typed", () => {
    expect(texts(textToChecklist("[ ] a\n${code}\n[x] b\nc\n${/code}\n[ ] d ${code}e\n  f${/code}", idMaker())!))
      .toEqual(["a", "${code}\n[x] b\nc\n${/code}", "d ${code}e\n  f${/code}"])
  })

  it("writes the lines of code as typed and reads them back", () => {
    const items = [entry("a", [entry("${code}\n  x\n${/code}"), entry("b\nc ${code}y\nz${/code}")])]
    const text = checklistToText(items)
    expect(text).toBe("[ ] a\n  [ ] ${code}\n  x\n${/code}\n  [ ] b\n      c ${code}y\nz${/code}")
    expect(shape(textToChecklist(text, idMaker())!)).toEqual(shape(items))
  })

  it("keeps a table in one entry, whether its lines are indented or not", () => {
    expect(texts(textToChecklist("a\n${table}\nx | y\n  1 | 2\n\n${/table}\nb", idMaker())!))
      .toEqual(["a", "${table}\nx | y\n1 | 2\n\n${/table}", "b"])
    expect(texts(textToChecklist("a\n    ${table}\nx | y\n      1 | 2\n${/table}\nb", idMaker())!))
      .toEqual(["a\n${table}\nx | y\n  1 | 2\n${/table}", "b"])
  })

  it("writes a table under its entry's marker, so its tags stay alone on their lines", () => {
    const items = [entry("a", [entry("${table}\nx|[ ] y\n---\n1|2\n${/table}", [], { checked: true }), entry("b\n${table:rows}\nc\n${/table}\nd")])]
    const text = checklistToText(items)
    expect(text).toBe("[ ] a\n  [x] \n      ${table}\n      x|[ ] y\n      ---\n      1|2\n      ${/table}\n  [ ] b\n      ${table:rows}\n      c\n      ${/table}\n      d")
    expect(findTables(text)).toHaveLength(2)
    expect(shape(textToChecklist(text, idMaker())!)).toEqual(shape(items))
  })

  it("puts a format that runs through a table into its cells", () => {
    const result = texts(textToChecklist("${b}a\n${table}\nx | y\n---\n1 | 2\n${/table}\nc${/b}", idMaker())!)
    expect(result).toEqual(["${b}a${/b}", "${table}\n${b}x | y\n---\n1 | 2${/b}\n${/table}", "${b}c${/b}"])
    expect(findTables(result[1]!)).toHaveLength(1)
  })

  it("refuses an entry that the added tags make too long", () => {
    const long = "x".repeat(MAX_ITEM_TEXT_LENGTH - 5)
    expect(textToChecklist(`\${b}${long}\ny\${/b}`, idMaker())).toBeNull()
    expect(textToChecklist(`\${b}${long.slice(4)}\ny\${/b}`, idMaker())).not.toBeNull()
  })
})

describe("flattenVisible", () => {
  const tree = [entry("a", [entry("b", [entry("c")])], { collapsed: false }), entry("d", [entry("e")], { collapsed: true }), entry("f")]

  it("lists entries in pre-order with their depth, skipping collapsed children", () => {
    expect(flattenVisible(tree).map(e => `${e.depth}${e.item.text}`)).toEqual(["0a", "1b", "2c", "0d", "0f"])
    expect(countVisible(tree)).toBe(5)
  })

  it("stops at the limit", () => {
    expect(flattenVisible(tree, 2).map(e => e.item.text)).toEqual(["a", "b"])
  })
})

describe("isNoteEmpty", () => {
  it.each([
    [{ title: " ", type: "Text", text: " \n", items: null }, true],
    [{ title: "", type: "Text", text: "x", items: null }, false],
    [{ title: "x", type: "Text", text: "", items: null }, false],
    [{ title: "", type: "Checklist", text: null, items: [entry(" ", [entry("")])] }, true],
    [{ title: "", type: "Checklist", text: null, items: [entry("", [entry("x")])] }, false]
  ] as const)("%o is %s", (note, expected) => {
    expect(isNoteEmpty({ ...note, items: note.items ? [...note.items] : null })).toBe(expected)
  })
})

describe("convertContent", () => {
  it("converts both ways", () => {
    const checklist = convertContent({ type: "Text", text: "a\n  [x] b", items: null }, "Checklist")!
    expect(checklist.text).toBeNull()
    expect(shape(checklist.items!)).toEqual(shape([entry("a", [entry("b", [], { checked: true })])]))
    expect(convertContent(checklist, "Text")).toEqual({ type: "Text", text: "[ ] a\n  [x] b", items: null })
  })

  it("refuses a checklist whose text would be too long", () => {
    const items = Array.from({ length: 60 }, (_, i) => entry(`${i}`.padEnd(MAX_ITEM_TEXT_LENGTH, "x")))
    expect(convertContent({ type: "Checklist", text: null, items }, "Text")).toBeNull()
    expect(60 * MAX_ITEM_TEXT_LENGTH > MAX_TEXT_LENGTH).toBe(true)
  })
})
