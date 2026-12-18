import type { NoteSnapshot } from "./noteDiff.ts"
import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { undoChange } from "./historyRestore.ts"

function text(value: string, title = "T"): NoteSnapshot {
  return { type: "Text", title, text: value, items: null }
}

function item(id: string, value: string, checked = false, children: ChecklistItemData[] = []): ChecklistItemData {
  return { id, text: value, checked, collapsed: false, children }
}

function list(items: ChecklistItemData[], title = "T"): NoteSnapshot {
  return { type: "Checklist", title, text: null, items }
}

describe("undoChange", () => {
  it.each([
    { name: "the latest change", before: "a\nb\nc", after: "a\nB\nc", now: "a\nB\nc", result: "a\nb\nc" },
    { name: "an older change, keeping a later edit elsewhere", before: "a\nb\nc\nd\ne", after: "a\nB\nc\nd\ne", now: "a\nB\nc\nd\nE", result: "a\nb\nc\nd\nE" },
    { name: "an added line", before: "a\nc", after: "a\nb\nc", now: "a\nb\nc\nlater", result: "a\nc\nlater" },
    { name: "a removed line", before: "a\nb\nc", after: "a\nc", now: "a\nc", result: "a\nb\nc" }
  ])("undoes $name", ({ before, after, now, result }) => {
    expect(undoChange(text(before), text(after), text(now))?.text).toBe(result)
  })

  it.each([
    { name: "a later edit of the same line", before: "a\nb\nc", after: "a\nB\nc", now: "a\nB2\nc" },
    { name: "a later edit of the next line", before: "a\nb\nc", after: "a\nB\nc", now: "a\nB\nC" }
  ])("refuses after $name", ({ before, after, now }) => {
    expect(undoChange(text(before), text(after), text(now))).toBeUndefined()
  })

  it("undoes a rename unless the title changed again", () => {
    expect(undoChange(text("a", "Old"), text("a", "New"), text("a b", "New"))).toEqual(text("a b", "Old"))
    expect(undoChange(text("a", "Old"), text("a", "New"), text("a", "Newer"))).toBeUndefined()
  })

  it("keeps a later rename when the change didn't rename", () => {
    expect(undoChange(text("a"), text("b"), text("b", "Renamed"))).toEqual(text("a", "Renamed"))
  })

  it("undoes a type change only while nothing changed since", () => {
    const before = text("[ ] x")
    const after = list([item("1", "x")])
    expect(undoChange(before, after, after)).toEqual(before)
    expect(undoChange(before, after, list([item("1", "x"), item("2", "y")]))).toBeUndefined()
  })

  it("undoes a tick and keeps later entries", () => {
    const before = list([item("a", "A"), item("b", "B")])
    const after = list([item("a", "A", true), item("b", "B")])
    const now = list([item("a", "A", true), item("b", "B"), item("c", "C")])
    expect(undoChange(before, after, now)).toEqual(list([item("a", "A"), item("b", "B"), item("c", "C")]))
  })

  it("removes an added entry and brings back a removed one", () => {
    const before = list([item("a", "A"), item("b", "B")])
    const after = list([item("a", "A"), item("c", "C")])
    expect(undoChange(before, after, after)).toEqual(before)
  })

  it("undoes a move", () => {
    const before = list([item("a", "A"), item("b", "B")])
    const after = list([item("a", "A", false, [item("b", "B")])])
    expect(undoChange(before, after, after)).toEqual(before)
  })

  it("refuses when a later edit touched an entry the change edited", () => {
    const before = list([item("a", "A"), item("b", "B")])
    const after = list([item("a", "A2"), item("b", "B")])
    expect(undoChange(before, after, list([item("a", "A3"), item("b", "B")]))).toBeUndefined()
    expect(undoChange(before, after, list([item("a", "A2", true), item("b", "B")]))).toBeUndefined()
    expect(undoChange(before, after, list([item("a", "A2"), item("b", "B2")]))).toEqual(list([item("a", "A"), item("b", "B2")]))
  })

  it("refuses when a later edit changed an entry the change added", () => {
    const before = list([item("a", "A")])
    const after = list([item("a", "A"), item("b", "B")])
    expect(undoChange(before, after, list([item("a", "A"), item("b", "B edited")]))).toBeUndefined()
  })
})
