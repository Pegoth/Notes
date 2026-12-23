import type { GroupState, NoteState } from "./historyState.ts"
import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { planGroupRestore, planGroupUndo, planNoteRestore, planNoteUndo, undoBody, withGroupParts, withNoteParts } from "./historyRestore.ts"

const live = new Set(["g", "h"])

function text(value: string, values: Partial<NoteState> = {}): NoteState {
  return { type: "Text", title: "T", text: value, items: null, groupId: null, sortKey: "a", pinned: false, ...values }
}

function item(id: string, value: string, checked = false, children: ChecklistItemData[] = []): ChecklistItemData {
  return { id, text: value, checked, collapsed: false, children }
}

function list(items: ChecklistItemData[]): NoteState {
  return { ...text(""), type: "Checklist", text: null, items }
}

function undoText(before: string, after: string, now: string) {
  return undoBody(text(before), text(after), text(now))?.text
}

function undoItems(before: ChecklistItemData[], after: ChecklistItemData[], now: ChecklistItemData[]) {
  return undoBody(list(before), list(after), list(now))?.items
}

describe("undoBody", () => {
  it.each([
    { name: "the latest change", before: "a\nb\nc", after: "a\nB\nc", now: "a\nB\nc", result: "a\nb\nc" },
    { name: "an older change, keeping a later edit elsewhere", before: "a\nb\nc\nd\ne", after: "a\nB\nc\nd\ne", now: "a\nB\nc\nd\nE", result: "a\nb\nc\nd\nE" },
    { name: "an added line", before: "a\nc", after: "a\nb\nc", now: "a\nb\nc\nlater", result: "a\nc\nlater" },
    { name: "a removed line", before: "a\nb\nc", after: "a\nc", now: "a\nc", result: "a\nb\nc" }
  ])("undoes $name", ({ before, after, now, result }) => {
    expect(undoText(before, after, now)).toBe(result)
  })

  it.each([
    { name: "a later edit of the same line", before: "a\nb\nc", after: "a\nB\nc", now: "a\nB2\nc" },
    { name: "a later edit of the next line", before: "a\nb\nc", after: "a\nB\nc", now: "a\nB\nC" }
  ])("refuses after $name", ({ before, after, now }) => {
    expect(undoText(before, after, now)).toBeUndefined()
  })

  it("undoes a type change only while nothing changed since", () => {
    const before = text("[ ] x")
    const after = list([item("1", "x")])
    expect(undoBody(before, after, after)).toEqual({ type: "Text", text: "[ ] x", items: null })
    expect(undoBody(before, after, list([item("1", "x"), item("2", "y")]))).toBeUndefined()
  })

  it("undoes a tick and keeps later entries", () => {
    const before = [item("a", "A"), item("b", "B")]
    const after = [item("a", "A", true), item("b", "B")]
    expect(undoItems(before, after, [...after, item("c", "C")])).toEqual([...before, item("c", "C")])
  })

  it("removes an added entry and brings back a removed one", () => {
    const before = [item("a", "A"), item("b", "B")]
    const after = [item("a", "A"), item("c", "C")]
    expect(undoItems(before, after, after)).toEqual(before)
  })

  it("undoes a move", () => {
    const before = [item("a", "A"), item("b", "B")]
    const after = [item("a", "A", false, [item("b", "B")])]
    expect(undoItems(before, after, after)).toEqual(before)
  })

  it("refuses when a later edit touched an entry the change edited", () => {
    const before = [item("a", "A"), item("b", "B")]
    const after = [item("a", "A2"), item("b", "B")]
    expect(undoItems(before, after, [item("a", "A3"), item("b", "B")])).toBeUndefined()
    expect(undoItems(before, after, [item("a", "A2", true), item("b", "B")])).toBeUndefined()
    expect(undoItems(before, after, [item("a", "A2"), item("b", "B2")])).toEqual([item("a", "A"), item("b", "B2")])
  })

  it("refuses when a later edit changed an entry the change added", () => {
    const before = [item("a", "A")]
    const after = [item("a", "A"), item("b", "B")]
    expect(undoItems(before, after, [item("a", "A"), item("b", "B edited")])).toBeUndefined()
  })
})

describe("planNoteUndo", () => {
  const before = text("1", { title: "Old", pinned: true, groupId: "g" })
  const after = text("2", { title: "New", groupId: "h" })

  it("offers every part of the change", () => {
    const plan = planNoteUndo(before, after, { ...after, sortKey: "z" }, live)
    expect(plan.options).toEqual([{ part: "title" }, { part: "body" }, { part: "pin" }, { part: "group" }])
    expect(plan.to).toEqual({ ...before, sortKey: "z" })
    expect(withNoteParts(plan.from, plan.to, new Set(["title", "pin"]))).toEqual({ ...after, title: "Old", pinned: true, sortKey: "z" })
  })

  it("offers only what the change did", () => {
    expect(planNoteUndo(text("1"), text("2"), text("2", { title: "Later", pinned: true }), live)).toEqual({
      from: text("2", { title: "Later", pinned: true }),
      to: text("1", { title: "Later", pinned: true }),
      options: [{ part: "body" }]
    })
  })

  it("blocks the parts that were changed again later, but not the others", () => {
    const plan = planNoteUndo(before, after, text("3", { title: "Newer" }), live)
    expect(plan.options).toEqual([{ part: "title", blocked: "changedLater" }, { part: "body", blocked: "changedLater" }, { part: "pin" }, { part: "group", blocked: "changedLater" }])
  })

  it("leaves out what is undone already", () => {
    expect(planNoteUndo(before, after, before, live).options).toEqual([])
  })

  it("blocks a group that is gone", () => {
    expect(planNoteUndo(text("1", { groupId: "gone" }), text("1"), text("1"), live).options).toEqual([{ part: "group", blocked: "groupGone" }])
  })
})

describe("planNoteRestore", () => {
  it("offers the parts that differ now", () => {
    const plan = planNoteRestore(text("now", { pinned: true }), text("then", { groupId: "g", sortKey: "b" }), live)
    expect(plan.options).toEqual([{ part: "body" }, { part: "pin" }, { part: "group" }])
    expect(withNoteParts(plan.from, plan.to, new Set(["title", "body", "pin", "group"]))).toEqual(text("then", { groupId: "g" }))
    expect(planNoteRestore(text("a"), text("a"), live).options).toEqual([])
  })

  it("brings a deleted note back with its title and body, and offers its pin and group", () => {
    const plan = planNoteRestore(null, text("then", { title: "Old", groupId: "g", pinned: true }), live)
    expect(plan.options).toEqual([{ part: "pin" }, { part: "group" }])
    expect(withNoteParts(plan.from, plan.to, new Set())).toEqual(text("then", { title: "Old" }))
    expect(planNoteRestore(null, text("then", { groupId: "gone" }), live).options).toEqual([{ part: "group", blocked: "groupGone" }])
  })
})

describe("a read-only note", () => {
  const before = text("then", { title: "Old", pinned: true })
  const after = text("now", { title: "New" })

  it("gets only its pin and group back", () => {
    const options = [{ part: "title", blocked: "readOnly" }, { part: "body", blocked: "readOnly" }, { part: "pin" }]
    expect(planNoteRestore(after, before, live, true).options).toEqual(options)
    expect(planNoteUndo(before, after, after, live, true).options).toEqual(options)
    // Also what a later edit changed again
    expect(planNoteUndo(before, after, text("later", { title: "Later" }), live, true).options).toEqual(options)
  })
})

describe("groups", () => {
  function group(name: string, hiddenFromHome = false, sortKey = "a"): GroupState {
    return { name, hiddenFromHome, sortKey }
  }

  it("restores the picked parts", () => {
    const plan = planGroupRestore(group("Now", false, "z"), group("Then", true))
    expect(plan.options).toEqual([{ part: "name" }, { part: "hidden" }])
    expect(withGroupParts(plan.from, plan.to, new Set(["hidden"]))).toEqual(group("Now", true, "z"))
  })

  it("brings a deleted group back with its name", () => {
    const plan = planGroupRestore(null, group("Then", true))
    expect(plan.options).toEqual([{ part: "hidden" }])
    expect(withGroupParts(plan.from, plan.to, new Set())).toEqual(group("Then"))
  })

  it("undoes what wasn't changed again later", () => {
    expect(planGroupUndo(group("A"), group("B", true), group("C", true))).toEqual({
      from: group("C", true),
      to: group("A"),
      options: [{ part: "name", blocked: "changedLater" }, { part: "hidden" }]
    })
    expect(planGroupUndo(group("A"), group("B"), group("A", true)).options).toEqual([])
  })
})
