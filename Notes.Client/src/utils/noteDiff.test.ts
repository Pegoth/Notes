import type { NoteSnapshot } from "./noteDiff.ts"
import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { bodyEqual, diffChecklist, diffLines, diffNote, diffWords, foldUnchanged } from "./noteDiff.ts"

function item(id: string, text: string, children: ChecklistItemData[] = [], checked = false, collapsed = false): ChecklistItemData {
  return { id, text, checked, collapsed, children }
}

describe("diffWords", () => {
  it.each([
    { before: "", after: "", segments: [] },
    { before: "a b", after: "a b", segments: [{ kind: "same", text: "a b" }] },
    { before: "", after: "new text", segments: [{ kind: "added", text: "new text" }] },
    { before: "buy milk", after: "buy oat milk", segments: [{ kind: "same", text: "buy " }, { kind: "added", text: "oat " }, { kind: "same", text: "milk" }] },
    { before: "one two three", after: "one 2 three", segments: [{ kind: "same", text: "one " }, { kind: "removed", text: "two" }, { kind: "added", text: "2" }, { kind: "same", text: " three" }] },
    { before: "gone", after: "", segments: [{ kind: "removed", text: "gone" }] },
    { before: "a végén", after: "a végén, javítva", segments: [{ kind: "same", text: "a végén" }, { kind: "added", text: ", javítva" }] }
  ])("compares \"$before\" with \"$after\"", ({ before, after, segments }) => {
    expect(diffWords(before, after)).toEqual(segments)
  })
})

describe("diffLines", () => {
  it("marks added and removed lines", () => {
    expect(diffLines("a\nb\nc", "a\nc\nd")).toEqual([
      { kind: "same", text: "a" },
      { kind: "removed", text: "b" },
      { kind: "same", text: "c" },
      { kind: "added", text: "d" }
    ])
  })

  it("shows a line edited in place as changed", () => {
    expect(diffLines("first\nbuy milk\nlast", "first\nbuy oat milk\nlast")).toEqual([
      { kind: "same", text: "first" },
      { kind: "changed", text: "buy oat milk", segments: [{ kind: "same", text: "buy " }, { kind: "added", text: "oat " }, { kind: "same", text: "milk" }] },
      { kind: "same", text: "last" }
    ])
  })

  it("shows a replaced line without a common word as removed and added", () => {
    expect(diffLines("apple", "pear")).toEqual([{ kind: "removed", text: "apple" }, { kind: "added", text: "pear" }])
  })

  it("treats null and empty text as no lines", () => {
    expect(diffLines(null, "a")).toEqual([{ kind: "added", text: "a" }])
    expect(diffLines("a", undefined)).toEqual([{ kind: "removed", text: "a" }])
  })
})

describe("foldUnchanged", () => {
  const rows = ["same", "same", "same", "added", "same", "same", "same", "same", "removed"].map((kind, i) => ({ kind, i }))

  it("keeps one row of context next to each change", () => {
    expect(foldUnchanged(rows).map(row => "rows" in row ? `gap${row.rows.length}` : row.i)).toEqual(["gap2", 2, 3, 4, "gap2", 7, 8])
  })

  it("folds a diff without changes whole", () => {
    expect(foldUnchanged(rows.slice(0, 3))).toEqual([{ kind: "gap", rows: rows.slice(0, 3) }])
  })
})

describe("diffChecklist", () => {
  it("marks unchanged, added and removed entries in place", () => {
    const before = [item("a", "A"), item("b", "B"), item("c", "C")]
    const after = [item("a", "A"), item("c", "C"), item("d", "D")]
    expect(diffChecklist(before, after).map(row => `${row.kind}:${row.id}`)).toEqual(["same:a", "removed:b", "same:c", "added:d"])
  })

  it("keeps removed children under their place", () => {
    const before = [item("a", "A", [item("a1", "A1"), item("a2", "A2")]), item("b", "B")]
    const after = [item("a", "A"), item("b", "B")]
    expect(diffChecklist(before, after).map(row => `${row.kind}:${row.id}:${row.depth}`)).toEqual(["same:a:0", "removed:a1:1", "removed:a2:1", "same:b:0"])
  })

  it("marks text changes, ticks and moves", () => {
    const before = [item("a", "milk"), item("b", "bread"), item("c", "eggs"), item("d", "jam")]
    const after = [item("a", "oat milk"), item("b", "bread", [], true), item("d", "jam", [item("c", "eggs")])]
    const rows = diffChecklist(before, after)
    expect(rows.map(row => ({ kind: row.kind, id: row.id, tick: row.tick, moved: row.moved }))).toEqual([
      { kind: "changed", id: "a", tick: undefined, moved: undefined },
      { kind: "changed", id: "b", tick: "ticked", moved: undefined },
      { kind: "same", id: "d", tick: undefined, moved: undefined },
      { kind: "changed", id: "c", tick: undefined, moved: true }
    ])
    expect(rows[0]!.segments).toEqual([{ kind: "added", text: "oat " }, { kind: "same", text: "milk" }])
  })

  it("marks a reordered entry as moved, not every entry", () => {
    const before = [item("a", "A"), item("b", "B"), item("c", "C")]
    const after = [item("c", "C"), item("a", "A"), item("b", "B")]
    expect(diffChecklist(before, after).filter(row => row.moved).map(row => row.id)).toEqual(["c"])
  })

  it("ignores collapsing", () => {
    expect(diffChecklist([item("a", "A", [item("b", "B")])], [item("a", "A", [item("b", "B")], false, true)]).every(row => row.kind === "same")).toBe(true)
  })
})

describe("diffNote", () => {
  it("shows a created note as all added", () => {
    const diff = diffNote(null, { type: "Text", title: "T", text: "a\nb" })
    expect(diff.title).toEqual([{ kind: "same", text: "T" }])
    expect(diff.parts).toEqual([{ type: "Text", lines: [{ kind: "added", text: "a" }, { kind: "added", text: "b" }] }])
  })

  it("shows a deleted checklist as all removed", () => {
    const diff = diffNote({ type: "Checklist", title: "Shopping list", items: [item("a", "A")] }, null)
    expect(diff.title).toEqual([{ kind: "removed", text: "Shopping list" }])
    expect(diff.parts).toEqual([{ type: "Checklist", rows: [{ kind: "removed", id: "a", depth: 0, checked: false, text: "A" }] }])
  })

  it("shows a type change as the old content removed and the new added", () => {
    const diff = diffNote({ type: "Text", title: "T", text: "a" }, { type: "Checklist", title: "T", items: [item("x", "a")] })
    expect(diff.parts.map(part => part.type)).toEqual(["Text", "Checklist"])
    expect(diff.parts[0]).toEqual({ type: "Text", lines: [{ kind: "removed", text: "a" }] })
    expect(diff.parts[1]).toEqual({ type: "Checklist", rows: [{ kind: "added", id: "x", depth: 0, checked: false, text: "a" }] })
  })

  it("marks a renamed title", () => {
    expect(diffNote({ type: "Text", title: "Shopping", text: "" }, { type: "Text", title: "Shopping list", text: "" }).title).toEqual([
      { kind: "same", text: "Shopping" },
      { kind: "added", text: " list" }
    ])
  })
})

describe("bodyEqual", () => {
  it("ignores collapsing and treats missing content as null", () => {
    expect(bodyEqual({ type: "Checklist", items: [item("a", "A")] }, { type: "Checklist", items: [item("a", "A", [], false, true)], text: null })).toBe(true)
    expect(bodyEqual({ type: "Text", text: "a" }, { type: "Text", text: "a", items: null })).toBe(true)
  })

  it.each([
    { name: "the text", a: { type: "Text", text: "a" }, b: { type: "Text", text: "b" } },
    { name: "the type", a: { type: "Text", text: "" }, b: { type: "Checklist", items: [] } },
    { name: "a tick", a: { type: "Checklist", items: [item("a", "A")] }, b: { type: "Checklist", items: [item("a", "A", [], true)] } },
    { name: "a nested entry", a: { type: "Checklist", items: [item("a", "A", [item("b", "B")])] }, b: { type: "Checklist", items: [item("a", "A"), item("b", "B")] } }
  ] as const)("sees a change of $name", ({ a, b }) => {
    expect(bodyEqual(a as NoteSnapshot, b as NoteSnapshot)).toBe(false)
  })
})
