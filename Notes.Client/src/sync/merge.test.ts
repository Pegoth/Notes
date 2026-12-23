import type { ChecklistItemData, DashboardItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { MAX_CHECKLIST_ITEMS } from "@/utils/checklistTree.ts"
import { conflictCopy, type DashboardFields, type GroupFields, MAX_TITLE_LENGTH, mergeDashboard, mergeGroup, mergeNote, type NoteFields } from "./merge.ts"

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

describe("mergeNote of a shared note", () => {
  const shared = { shared: true, readOnly: false }
  const readOnly = { shared: true, readOnly: true }
  const base = text("a\nb\nc")

  it("keeps a local delete, whatever the others wrote", () => {
    const deleted = { ...tombstone }
    expect(mergeNote(base, deleted, text("x"), shared)).toEqual({ fields: deleted, conflict: false })
    expect(mergeNote(base, deleted, text("x"), readOnly)).toEqual({ fields: deleted, conflict: false })
    expect(mergeNote(base, deleted, tombstone, shared)).toEqual({ fields: tombstone, conflict: false })
  })

  it("takes a delete from another device, unless there is new text here", () => {
    const moved = text("a\nb\nc", { groupId: "g", pinned: true, sortKey: "a5" })
    expect(mergeNote(base, moved, tombstone, shared)).toEqual({ fields: tombstone, conflict: false })
    const edited = text("x")
    expect(mergeNote(base, edited, tombstone, shared)).toEqual({ fields: edited, conflict: false })
    expect(mergeNote(base, moved, tombstone).fields).toEqual(moved)
  })

  it("merges edits like the user's own", () => {
    expect(mergeNote(base, text("A\nb\nc"), text("a\nb\nC"), shared)).toEqual({ fields: text("A\nb\nC"), conflict: false })
  })

  it("lets the server's content win in a read-only note, and keeps the rest of the note", () => {
    const local = text("a\nb\nc", { groupId: "g", pinned: true })
    const server = text("x", { title: "New", sortKey: "a7" })
    expect(mergeNote(base, local, server, readOnly)).toEqual({ fields: { ...server, groupId: "g", pinned: true }, conflict: false })
  })

  it.each([
    ["text", text("A\nb\nc", { groupId: "g" }), { groupId: "g" }],
    ["the title", text("a\nb\nc", { title: "Mine" }), {}],
    ["the type", checklist([item("a")]), {}]
  ])("moves %s written before the note became read-only to a conflict copy, also when it would merge", (_, local, kept) => {
    for (const server of [base, text("a\nb\nC")]) {
      expect(mergeNote(base, local, server, readOnly)).toEqual({ fields: { ...server, ...kept }, conflict: true })
    }
  })

  it("makes no copy of what the server has already", () => {
    expect(mergeNote(base, text("x"), text("x"), readOnly)).toEqual({ fields: text("x"), conflict: false })
    expect(mergeNote(null, text("x"), text("x"), readOnly).conflict).toBe(false)
  })

  it("keeps which entries are collapsed here in a read-only checklist", () => {
    const before = checklist([item("a", { children: [item("b")] }), item("c")])
    const local = checklist([item("a", { collapsed: true, children: [item("b")] }), item("c")])
    const server = checklist([item("a", { children: [item("b", { checked: true })] }), item("c"), item("d")])
    expect(mergeNote(before, local, server, readOnly)).toEqual({
      fields: checklist([item("a", { collapsed: true, children: [item("b", { checked: true })] }), item("c"), item("d")]),
      conflict: false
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

describe("mergeDashboard", () => {
  function tile(noteId: string, x = 0, y = 0, width = 1, height = 1, page: string | null = null, inDrawer = false): DashboardItemData {
    return { page, noteId, inDrawer, x, y, width, height }
  }

  function dashboard(items: DashboardItemData[], fields: Partial<DashboardFields> = {}): DashboardFields {
    return { deleted: false, name: "Desk", sortKey: "a0", columns: 4, rows: 3, items, ...fields }
  }

  const sorted = (fields: DashboardFields) => ({ ...fields, items: fields.items.toSorted((a, b) => `${a.page}${a.noteId}`.localeCompare(`${b.page}${b.noteId}`)) })
  const base = dashboard([tile("a"), tile("b", 1), tile("c", 2)])
  const tombstone: DashboardFields = { deleted: true, name: "", sortKey: "a0", columns: 4, rows: 3, items: [] }

  it.each([
    ["equal sides, items in another order", base, dashboard([tile("c", 2), tile("a"), tile("b", 1)]), base, base],
    ["only the server changed", base, base, dashboard([tile("a", 3)]), dashboard([tile("a", 3)])],
    ["deleted on both sides", base, { ...base, deleted: true }, tombstone, tombstone],
    ["a local delete loses to an edit", base, { ...base, deleted: true }, dashboard([tile("a", 3)]), dashboard([tile("a", 3)])],
    ["an edit beats a server delete", base, dashboard([tile("a", 3)]), tombstone, dashboard([tile("a", 3)])]
  ])("%s", (_, b, local, server, expected) => {
    expect(sorted(mergeDashboard(b, local, server))).toEqual(sorted(expected))
  })

  it.each([
    ["moves of different notes both stay", [tile("a", 3), tile("b", 1), tile("c", 2)], [tile("a"), tile("b", 1, 1), tile("c", 2)], [tile("a", 3), tile("b", 1, 1), tile("c", 2)]],
    ["the same note moved on both sides: local wins", [tile("a", 3), tile("b", 1), tile("c", 2)], [tile("a", 0, 2), tile("b", 1), tile("c", 2)], [tile("a", 3), tile("b", 1), tile("c", 2)]],
    ["additions on both sides stay", [...base.items, tile("d", 3)], [...base.items, tile("e", 0, 1)], [...base.items, tile("d", 3), tile("e", 0, 1)]],
    ["a removal stands", [tile("a"), tile("b", 1)], base.items, [tile("a"), tile("b", 1)]],
    ["a removal on the server stands", base.items, [tile("a"), tile("b", 1)], [tile("a"), tile("b", 1)]],
    ["a moved item survives a removal on the other side", [tile("a"), tile("b", 1)], [tile("a"), tile("b", 1), tile("c", 3)], [tile("a"), tile("b", 1), tile("c", 3)]],
    ["pages are apart", [...base.items, tile("a", 2, 0, 1, 1, "g")], [...base.items, tile("a", 1, 0, 1, 1, "h")], [...base.items, tile("a", 2, 0, 1, 1, "g"), tile("a", 1, 0, 1, 1, "h")]],
    ["a note put in the drawer beats a move on the other side", [tile("a", 0, 0, 1, 1, null, true), tile("b", 1), tile("c", 2)], [tile("a", 3), tile("b", 1), tile("c", 2)], [tile("a", 0, 0, 1, 1, null, true), tile("b", 1), tile("c", 2)]]
  ])("%s", (_, local, server, expected) => {
    expect(sorted(mergeDashboard(base, dashboard(local), dashboard(server)))).toEqual(sorted(dashboard(expected)))
  })

  it("takes each changed field from its side", () => {
    const result = mergeDashboard(base, dashboard(base.items, { name: "Local" }), dashboard(base.items, { sortKey: "a5", rows: 4 }))
    expect(result).toMatchObject({ name: "Local", sortKey: "a5", columns: 4, rows: 4 })
  })

  it("scales each side to the merged size before merging the items", () => {
    // Local doubled the columns and scaled its items; the server moved c meanwhile
    const local = dashboard([tile("a"), tile("b", 2, 0, 2), tile("c", 4, 0, 2)], { columns: 8 })
    const server = dashboard([tile("a"), tile("b", 1), tile("c", 3)])
    expect(sorted(mergeDashboard(base, local, server))).toEqual(sorted(dashboard([tile("a"), tile("b", 2, 0, 2), tile("c", 6, 0, 2)], { columns: 8 })))
  })

  it("keeps the places in the drawer when it scales", () => {
    // Local doubled the rows: a moved and grew, b kept its place in the drawer and its last size doubled
    const local = dashboard([tile("a", 0, 2, 2, 4), tile("b", 0, 1, 1, 2, null, true)], { rows: 6 })
    const server = dashboard([tile("a", 0, 0, 1, 1, null, true), tile("b", 0, 1, 1, 1, null, true), tile("c", 0, 2, 1, 1, null, true)])
    const merged = mergeDashboard(dashboard([tile("a", 0, 1, 2, 2), tile("b", 0, 1, 1, 1, null, true)]), local, server)
    expect(sorted(merged)).toEqual(sorted(dashboard([tile("a", 0, 0, 1, 2, null, true), tile("b", 0, 1, 1, 2, null, true), tile("c", 0, 2, 1, 2, null, true)], { rows: 6 })))
  })

  it("keeps both sides' items without a common version, local first", () => {
    const result = mergeDashboard(null, dashboard([tile("a", 1)]), dashboard([tile("a", 2), tile("b")]))
    expect(sorted(result)).toEqual(sorted(dashboard([tile("a", 1), tile("b")])))
  })
})
