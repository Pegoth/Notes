import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { MAX_CHECKLIST_ITEMS } from "@/utils/checklistTree.ts"
import { conflictCopy, type GroupFields, MAX_TITLE_LENGTH, mergeGroup, mergeNote, type NoteFields } from "./merge.ts"

function text(value: string, fields: Partial<NoteFields> = {}): NoteFields {
  return { deleted: false, groupId: null, type: "Text", title: "Title", text: value, items: null, sortKey: "a0", pinned: false, ...fields }
}

function checklist(items: ChecklistItemData[], fields: Partial<NoteFields> = {}): NoteFields {
  return { deleted: false, groupId: null, type: "Checklist", title: "Title", text: null, items, sortKey: "a0", pinned: false, ...fields }
}

function item(id: string, fields: Partial<ChecklistItemData> = {}): ChecklistItemData {
  return { id, text: id, checked: false, collapsed: false, children: [], ...fields }
}

const tombstone: NoteFields = { deleted: true, groupId: null, type: "Text", title: "", text: null, items: null, sortKey: "a0", pinned: false }

describe("mergeNote", () => {
  const base = text("a\nb\nc")

  describe("shortcuts", () => {
    it.each([
      ["equal sides", base, text("x"), text("x"), text("x")],
      ["only the server changed", base, base, text("x"), text("x")],
      ["only local changed", base, text("x"), base, text("x")],
      ["deleted on both sides", base, { ...base, deleted: true }, tombstone, tombstone]
    ])("%s", (_, b, local, server, expected) => {
      expect(mergeNote(b, local, server)).toEqual({ fields: expected, conflict: false })
    })
  })

  describe("edit beats delete", () => {
    it("takes the server's edit over a local delete", () => {
      const server = text("x")
      expect(mergeNote(base, { ...base, deleted: true }, server)).toEqual({ fields: server, conflict: false })
    })

    it("keeps the local edit over a server delete", () => {
      const local = text("x")
      expect(mergeNote(base, local, tombstone)).toEqual({ fields: local, conflict: false })
    })
  })

  describe("fields", () => {
    it("takes each changed field from its side", () => {
      const result = mergeNote(base, text("a\nb\nc", { title: "Local" }), text("a\nb\nc", { sortKey: "a5", groupId: "g", pinned: true }))
      expect(result).toEqual({ fields: text("a\nb\nc", { title: "Local", sortKey: "a5", groupId: "g", pinned: true }), conflict: false })
    })

    it.each([
      ["title", { title: "Local" }, { title: "Server" }],
      ["groupId", { groupId: "local" }, { groupId: "server" }],
      ["sortKey", { sortKey: "a1" }, { sortKey: "a2" }]
    ])("lets local win when both changed %s", (_, local: Partial<NoteFields>, server: Partial<NoteFields>) => {
      expect(mergeNote(base, text("a\nb\nc", local), text("a\nb\nc", server)).fields).toMatchObject(local)
    })

    it("keeps a local unpin next to a server edit", () => {
      const pinned = text("a", { pinned: true })
      expect(mergeNote(pinned, text("a"), text("a", { pinned: true, title: "Server" })).fields).toEqual(text("a", { title: "Server" }))
    })

    it("moves a note out of a group only when local did", () => {
      const grouped = text("a", { groupId: "g" })
      expect(mergeNote(grouped, text("a", { groupId: null }), text("b", { groupId: "g" })).fields.groupId).toBeNull()
      expect(mergeNote(grouped, text("b", { groupId: "g" }), text("a", { groupId: null })).fields.groupId).toBeNull()
    })
  })

  describe("text", () => {
    it("merges changes on different lines", () => {
      expect(mergeNote(base, text("A\nb\nc"), text("a\nb\nC"))).toEqual({ fields: text("A\nb\nC"), conflict: false })
    })

    it("can't merge changes on the same line", () => {
      const server = text("a\nY\nc")
      expect(mergeNote(base, text("a\nX\nc"), server)).toEqual({ fields: server, conflict: true })
    })

    it("can't merge different texts without a base", () => {
      expect(mergeNote(null, text("x"), text("y")).conflict).toBe(true)
    })

    it("merges against a tombstone base as if there were none", () => {
      expect(mergeNote(tombstone, text("x"), text("y")).conflict).toBe(true)
      expect(mergeNote(tombstone, text("x", { title: "L" }), text("x", { title: "S" })).fields.title).toBe("L")
    })
  })

  describe("type", () => {
    const converted = checklist([item("a"), item("b"), item("c")])

    it("takes the conversion when the other side changed only other fields", () => {
      const result = mergeNote(base, converted, text("a\nb\nc", { title: "Server" }))
      expect(result).toEqual({ fields: { ...converted, title: "Server" }, conflict: false })
    })

    it("can't merge a conversion with a content change", () => {
      expect(mergeNote(base, converted, text("a\nb\nC")).conflict).toBe(true)
      expect(mergeNote(base, text("a\nb\nC"), converted).conflict).toBe(true)
    })

    it("can't merge two different conversions", () => {
      expect(mergeNote(base, converted, checklist([item("x")])).conflict).toBe(true)
    })
  })

  describe("checklists", () => {
    const listBase = checklist([item("A"), item("B")])

    it("merges entry by entry", () => {
      const result = mergeNote(listBase, checklist([item("A", { checked: true }), item("B")]), checklist([item("A"), item("B", { text: "B2" }), item("C")]))
      expect(result).toEqual({ fields: checklist([item("A", { checked: true }), item("B", { text: "B2" }), item("C")]), conflict: false })
    })

    it("can't merge into too many entries", () => {
      const local = checklist(Array.from({ length: 1000 }, (_, i) => item(`L${i}`)))
      const server = checklist(Array.from({ length: MAX_CHECKLIST_ITEMS - 999 }, (_, i) => item(`S${i}`)))
      expect(mergeNote(checklist([]), local, server).conflict).toBe(true)
    })
  })
})

describe("conflictCopy", () => {
  const suffix = " (conflict copy)"

  it("adds the suffix and the new key", () => {
    expect(conflictCopy(text("x", { title: "Shopping" }), suffix, "a1")).toEqual(text("x", { title: "Shopping (conflict copy)", sortKey: "a1" }))
  })

  it("keeps the title within the limit", () => {
    const title = conflictCopy(text("x", { title: "t".repeat(MAX_TITLE_LENGTH) }), suffix, "a1").title
    expect(title).toHaveLength(MAX_TITLE_LENGTH)
    expect(title.endsWith(suffix)).toBe(true)
  })

  it("names an untitled note by the suffix alone", () => {
    expect(conflictCopy(text("x", { title: "" }), suffix, "a1").title).toBe("(conflict copy)")
  })
})

describe("mergeGroup", () => {
  const group = (name: string, deleted = false, fields: Partial<GroupFields> = {}): GroupFields => ({ name, deleted, sortKey: "a0", hiddenFromHome: false, ...fields })
  const base = group("Base")

  it.each([
    ["equal sides", base, group("X"), group("X"), group("X")],
    ["only the server changed", base, base, group("S"), group("S")],
    ["only local changed", base, group("L"), base, group("L")],
    ["both renamed", base, group("L"), group("S"), group("L")],
    ["deleted on both sides", base, group("Base", true), group("", true), group("", true)],
    ["local delete, server rename", base, group("Base", true), group("S"), group("S")],
    ["server delete, local rename", base, group("L"), group("", true), group("L")],
    ["no base", null, group("L"), group("S"), group("L")],
    ["local move, server hide", base, group("Base", false, { sortKey: "b" }), group("Base", false, { hiddenFromHome: true }), group("Base", false, { sortKey: "b", hiddenFromHome: true })],
    ["both moved", base, group("Base", false, { sortKey: "b" }), group("Base", false, { sortKey: "c" }), group("Base", false, { sortKey: "b" })],
    ["local show, server rename", group("Base", false, { hiddenFromHome: true }), base, group("S", false, { hiddenFromHome: true }), group("S")]
  ])("%s", (_, b, local, server, expected) => {
    expect(mergeGroup(b, local, server)).toEqual(expected)
  })
})
