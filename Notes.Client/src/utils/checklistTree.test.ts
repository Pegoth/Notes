import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import {
  type DropPosition,
  findItem,
  flattenVisible,
  indentItem,
  insertItemAfter,
  itemsEqual,
  MAX_CHECKLIST_DEPTH,
  MAX_ITEM_TEXT_LENGTH,
  mergeItem,
  moveItem,
  newItem,
  outdentItem,
  placeTicked,
  projectDrop,
  removeItem,
  reuseItems,
  setItemText,
  splitItem,
  toggleItemChecked,
  toggleItemCollapsed,
  treeDepth
} from "./checklistTree.ts"

function item(id: string, children: ChecklistItemData[] = [], flags: { checked?: boolean, collapsed?: boolean } = {}): ChecklistItemData {
  return { id, text: id, checked: flags.checked ?? false, collapsed: flags.collapsed ?? false, children }
}

// The operations must never change their input: freezing it makes any write throw
function frozen<T>(value: T): T {
  if (value && typeof value === "object") {
    for (const child of Object.values(value)) {
      frozen(child)
    }

    Object.freeze(value)
  }

  return value
}

// The structure as text: "A[A1,A2],B"
function shape(items: readonly ChecklistItemData[]): string {
  return items.map(entry => entry.children.length > 0 ? `${entry.id}[${shape(entry.children)}]` : entry.id).join(",")
}

// A chain of nested entries, `levels` deep: "D1[D2[…]]"
function chain(levels: number, level = 1): ChecklistItemData {
  return item(`D${level}`, level < levels ? [chain(levels, level + 1)] : [])
}

// Two siblings X and Y at the given depth, under a chain of single entries: "D1[D2[…[X,Y]]]"
function siblingsAt(depth: number): ChecklistItemData[] {
  let entries = [item("X"), item("Y")]
  for (let level = depth - 1; level >= 1; level--) {
    entries = [item(`D${level}`, entries)]
  }

  return frozen(entries)
}

// The structure with each entry's text: "A=Shop[A1=Milk],B=Call"
function texts(items: readonly ChecklistItemData[]): string {
  return items.map(entry => `${entry.id}=${entry.text}${entry.children.length > 0 ? `[${texts(entry.children)}]` : ""}`).join(",")
}

// A=Shopping[A1=Milk],B=Call
function shopping() {
  return frozen([{ ...item("A", [{ ...item("A1"), text: "Milk" }]), text: "Shopping" }, { ...item("B"), text: "Call" }])
}

// A[A1[A1a],A2],B,C[C1]
function sample() {
  return frozen([
    item("A", [item("A1", [item("A1a")]), item("A2")]),
    item("B"),
    item("C", [item("C1")])
  ])
}

describe("flattenVisible", () => {
  it("can hide the children of one entry", () => {
    expect(flattenVisible(sample(), Infinity, "A").map(row => `${row.item.id}:${row.depth}`)).toEqual(["A:0", "B:0", "C:0", "C1:1"])
  })
})

describe("itemsEqual", () => {
  it("can leave out which entries are collapsed, at every level", () => {
    const list = [item("A", [item("B", [item("C")])])]
    const collapsed = [item("A", [item("B", [item("C")], { collapsed: true })])]
    expect(itemsEqual(list, collapsed)).toBe(false)
    expect(itemsEqual(list, collapsed, true)).toBe(true)
    expect(itemsEqual(list, [item("A", [item("B", [item("C", [], { checked: true })], { collapsed: true })])], true)).toBe(false)
  })
})

describe("reuseItems", () => {
  it("keeps the objects of the entries that are the same, with all below them", () => {
    const shown = frozen([item("A", [item("A1"), item("A2")]), item("B", [item("B1")]), item("C")])
    const stored = frozen(structuredClone([item("C"), item("A", [item("A1"), { ...item("A2"), text: "new" }]), item("B", [item("B1")]), item("D")]))
    const result = reuseItems(shown, stored)
    expect(result).toEqual(stored)
    expect(result[0]).toBe(shown[2])
    expect(result[1]).not.toBe(shown[0])
    expect(result[1]!.children.at(0)).toBe(shown[0]!.children.at(0))
    expect(result[2]).toBe(shown[1])
  })

  it("notices ticks, collapsing, and entries that came, went or changed their place below", () => {
    const shown = frozen([item("A", [item("A1"), item("A2")])])
    for (const stored of [
      [item("A", [item("A1"), item("A2")], { checked: true })],
      [item("A", [item("A1"), item("A2")], { collapsed: true })],
      [item("A", [item("A2"), item("A1")])],
      [item("A", [item("A1")])],
      [item("A", [item("A1"), item("A2"), item("A3")])]
    ]) {
      const result = reuseItems(shown, stored)
      expect(result).toEqual(stored)
      expect(result[0]).not.toBe(shown[0])
    }
  })
})

describe("setItemText", () => {
  it("changes one entry and shares the untouched subtrees", () => {
    const items = sample()
    const result = setItemText(items, "A1a", "new")
    expect(findItem(result, "A1a")!.text).toBe("new")
    expect(findItem(items, "A1a")!.text).toBe("A1a")
    expect(result[1]).toBe(items[1])
    expect(result[0]!.children.at(1)).toBe(items[0]!.children.at(1))
  })

  it("returns an unchanged copy for an unknown id", () => {
    expect(shape(setItemText(sample(), "X", "new"))).toBe(shape(sample()))
  })
})

describe("toggleItemChecked", () => {
  it("ticks the entry and all its descendants, but not its parent", () => {
    const result = toggleItemChecked(sample(), "A1")
    expect(findItem(result, "A1")!.checked).toBe(true)
    expect(findItem(result, "A1a")!.checked).toBe(true)
    expect(findItem(result, "A")!.checked).toBe(false)
    expect(findItem(result, "A2")!.checked).toBe(false)
  })

  it("unticks the whole subtree, also descendants that differed", () => {
    const items = frozen([item("A", [item("A1", [], { checked: true }), item("A2")], { checked: true })])
    const result = toggleItemChecked(items, "A")
    expect([findItem(result, "A"), findItem(result, "A1"), findItem(result, "A2")].map(entry => entry!.checked)).toEqual([false, false, false])
  })
})

describe("placeTicked", () => {
  // Entries of one level: "A xB ---" has A, the ticked B and a separator
  function level(entries: string): ChecklistItemData[] {
    return entries.split(" ").map(entry => {
      const id = entry.replace(/^x/, "")
      return item(id, [], { checked: entry !== id })
    })
  }

  function show(items: readonly ChecklistItemData[]) {
    return items.map(entry => (entry.checked ? "x" : "") + entry.id).join(" ")
  }

  // The entries as they are right after the tick, the entry that was toggled, and the outcome with and without honoring the separators
  it.each<[string, string, string, string, string]>([
    ["a ticked entry goes to the end", "xA B C --- D", "A", "B C --- D xA", "B C xA --- D"],
    ["after the entries ticked before it", "A xB C xD --- E xF", "B", "A C xD --- E xF xB", "A C xD xB --- E xF"],
    ["in the last part both ends are the same", "A --- xB C", "B", "A --- C xB", "A --- C xB"],
    ["only the next separator counts", "A --- xB C ---- D", "B", "A --- C ---- D xB", "A --- C xB ---- D"],
    ["at the end it stays", "A B xC", "C", "A B xC", "A B xC"],
    ["before a separator it stays only when that is honored", "A xB --- C", "B", "A --- C xB", "A xB --- C"],
    ["an unticked entry goes above the ticked ones at the end", "A xB xC D", "D", "A D xB xC", "A D xB xC"],
    ["also from between them", "A xB C xD", "C", "A C xB xD", "A C xB xD"],
    ["above those of its own part", "A xB C --- xD", "C", "A xB C --- xD", "A C xB --- xD"],
    ["with unticked entries after it, it stays", "A xB C D xE", "C", "A xB C D xE", "A xB C D xE"],
    ["not past a separator, even if that is ticked", "A xB x--- C", "C", "A xB x--- C", "A xB x--- C"],
    ["a separator has no checkbox, so it stays", "x--- A B", "---", "x--- A B", "x--- A B"],
    ["an unknown entry changes nothing", "xA B", "X", "xA B", "xA B"]
  ])("%s", (_, entries, id, bottom, separator) => {
    const items = frozen(level(entries))
    expect(show(placeTicked(items, id, false) ?? items)).toBe(bottom)
    expect(show(placeTicked(items, id, true) ?? items)).toBe(separator)
  })

  it("says when nothing moves", () => {
    expect(placeTicked(level("A xB"), "B", false)).toBeUndefined()
    expect(placeTicked(level("A B"), "A", false)).toBeUndefined()
  })

  it("leaves a slider where it is", () => {
    const slider = { ...item("S", [], { checked: true }), text: "${slider:x/1/5/10}Servings${/slider}" }
    expect(placeTicked([slider, item("A")], "S", false)).toBeUndefined()
  })

  it("moves the entry with its sub-entries, and a sub-entry only within its parent", () => {
    expect(shape(placeTicked(toggleItemChecked(sample(), "A"), "A", false)!)).toBe("B,C[C1],A[A1[A1a],A2]")
    expect(shape(placeTicked(toggleItemChecked(sample(), "A1"), "A1", false)!)).toBe("A[A2,A1[A1a]],B,C[C1]")
  })
})

describe("toggleItemCollapsed", () => {
  it("flips only the entry's flag", () => {
    const result = toggleItemCollapsed(sample(), "A")
    expect(findItem(result, "A")!.collapsed).toBe(true)
    expect(findItem(result, "A1")!.collapsed).toBe(false)
    expect(findItem(toggleItemCollapsed(result, "A"), "A")!.collapsed).toBe(false)
  })
})

describe("insertItemAfter", () => {
  it.each([
    ["after an entry with children, it comes after the subtree", "A", "A[A1[A1a],A2],N,B,C[C1]"],
    ["after a nested entry", "A1", "A[A1[A1a],N,A2],B,C[C1]"],
    ["after the last child", "C1", "A[A1[A1a],A2],B,C[C1,N]"],
    ["null appends to the root", null, "A[A1[A1a],A2],B,C[C1],N"],
    ["an unknown id changes nothing", "X", "A[A1[A1a],A2],B,C[C1]"]
  ])("%s", (_, afterId, expected) => {
    expect(shape(insertItemAfter(sample(), afterId, newItem("N")))).toBe(expected)
  })

  it("inserts after a collapsed entry's hidden subtree", () => {
    const items = frozen([item("A", [item("A1")], { collapsed: true }), item("B")])
    expect(shape(insertItemAfter(items, "A", newItem("N")))).toBe("A[A1],N,B")
  })
})

describe("splitItem", () => {
  it.each<[string, string, number, number, string, string]>([
    ["in the middle: the rest moves to a new entry after the subtree", "A", 4, 4, "A=Shop[A1=Milk],N=ping,B=Call", "N"],
    ["at the end: the new entry is empty", "A", 8, 8, "A=Shopping[A1=Milk],N=,B=Call", "N"],
    ["at the start: an empty entry goes before, and the text keeps its children", "A", 0, 0, "N=,A=Shopping[A1=Milk],B=Call", "A"],
    ["a selection is dropped", "A", 2, 6, "A=Sh[A1=Milk],N=ng,B=Call", "N"],
    ["a selection from the start splits rather than inserting before", "A", 0, 4, "A=[A1=Milk],N=ping,B=Call", "N"],
    ["a nested entry gets a nested sibling", "A1", 2, 2, "A=Shopping[A1=Mi,N=lk],B=Call", "N"],
    ["an unknown id changes nothing", "X", 1, 1, "A=Shopping[A1=Milk],B=Call", "X"]
  ])("%s", (_, id, start, end, expected, focusId) => {
    const items = shopping()
    const result = splitItem(items, id, findItem(items, id)?.text ?? "", start, end, "N")
    expect(texts(result.items)).toBe(expected)
    expect(result.focusId).toBe(focusId)
  })

  it("splits an empty entry into two empty ones", () => {
    const items = frozen([{ ...item("A"), text: "" }])
    expect(texts(splitItem(items, "A", "", 0, 0, "N").items)).toBe("A=,N=")
  })

  it("uses the given text, which can be newer than the tree's", () => {
    expect(texts(splitItem(shopping(), "B", "Call mum", 4, 4, "N").items)).toBe("A=Shopping[A1=Milk],B=Call,N= mum")
  })

  it("leaves the new entry unchecked and keeps the entry's flags", () => {
    const items = frozen([{ ...item("A", [item("A1")], { checked: true, collapsed: true }), text: "Done" }])
    const result = splitItem(items, "A", "Done", 2, 2, "N").items
    expect(findItem(result, "A")).toMatchObject({ text: "Do", checked: true, collapsed: true })
    expect(findItem(result, "N")).toMatchObject({ text: "ne", checked: false, collapsed: false, children: [] })
  })
})

describe("removeItem", () => {
  it.each([
    ["a leaf", "B", "A[A1[A1a],A2],C[C1]"],
    ["a root entry with all its descendants", "A", "B,C[C1]"],
    ["a nested entry with its descendants", "A1", "A[A2],B,C[C1]"],
    ["an unknown id changes nothing", "X", "A[A1[A1a],A2],B,C[C1]"]
  ])("%s", (_, id, expected) => {
    expect(shape(removeItem(sample(), id))).toBe(expected)
  })
})

describe("mergeItem", () => {
  it.each<[string, string, string, string]>([
    ["into the last shown entry of the previous subtree", "B", "A1", "A=Shopping[A1=MilkCall]"],
    ["a first child into its parent", "A1", "A", "A=ShoppingMilk,B=Call"]
  ])("%s", (_, id, intoId, expected) => {
    const items = shopping()
    expect(texts(mergeItem(items, id, intoId, findItem(items, id)!.text)!)).toBe(expected)
  })

  it("removes an empty entry", () => {
    const items = frozen([{ ...item("A"), text: "Shopping" }, { ...item("B"), text: "" }])
    expect(texts(mergeItem(items, "B", "A", "")!)).toBe("A=Shopping")
  })

  it("uses the given text, which can be newer than the tree's", () => {
    expect(texts(mergeItem(shopping(), "B", "A1", " and call")!)).toBe("A=Shopping[A1=Milk and call]")
  })

  it("keeps the other entry's flags and children", () => {
    const items = frozen([{ ...item("A", [item("A1")], { checked: true, collapsed: true }), text: "Done" }, { ...item("B", [], { checked: false }), text: "!" }])
    const result = mergeItem(items, "B", "A", "!")!
    expect(texts(result)).toBe("A=Done![A1=A1]")
    expect(findItem(result, "A")).toMatchObject({ checked: true, collapsed: true })
  })

  it("allows a joined text of exactly the maximum length", () => {
    const items = frozen([{ ...item("A"), text: "a".repeat(MAX_ITEM_TEXT_LENGTH - 1) }, { ...item("B"), text: "b" }])
    expect(findItem(mergeItem(items, "B", "A", "b")!, "A")!.text).toHaveLength(MAX_ITEM_TEXT_LENGTH)
  })

  it.each<[string, ChecklistItemData[], string, string, string]>([
    ["an entry with children", sample(), "C", "B", "C"],
    ["a joined text that would be too long", frozen([{ ...item("A"), text: "a".repeat(MAX_ITEM_TEXT_LENGTH) }, { ...item("B"), text: "b" }]), "B", "A", "b"],
    ["into itself", sample(), "B", "B", "B"],
    ["an unknown entry", sample(), "X", "B", "X"],
    ["into an unknown entry", sample(), "B", "X", "B"]
  ])("refuses %s", (_, items, id, intoId, text) => {
    expect(mergeItem(items, id, intoId, text)).toBeUndefined()
  })
})

describe("indentItem", () => {
  it.each<[string, string, string]>([
    ["a root entry under the previous one, after its children", "C", "A[A1[A1a],A2],B[C[C1]]"],
    ["a child under its previous sibling", "A2", "A[A1[A1a,A2]],B,C[C1]"],
    ["an entry with its subtree", "B", "A[A1[A1a],A2,B],C[C1]"]
  ])("moves %s", (_, id, expected) => {
    expect(shape(indentItem(sample(), id)!)).toBe(expected)
  })

  it("expands the collapsed new parent", () => {
    const items = frozen([item("A", [item("A1")], { collapsed: true }), item("B")])
    const result = indentItem(items, "B")!
    expect(shape(result)).toBe("A[A1,B]")
    expect(findItem(result, "A")!.collapsed).toBe(false)
  })

  it("shares the untouched subtrees", () => {
    const items = sample()
    const result = indentItem(items, "B")!
    expect(findItem(result, "A1")).toBe(findItem(items, "A1"))
    expect(findItem(result, "C")).toBe(findItem(items, "C"))
  })

  it("allows the maximum depth", () => {
    const result = indentItem(siblingsAt(MAX_CHECKLIST_DEPTH - 1), "Y")!
    expect(treeDepth(result)).toBe(MAX_CHECKLIST_DEPTH)
    expect(findItem(result, "X")!.children.map(child => child.id)).toEqual(["Y"])
  })

  it.each<[string, ChecklistItemData[], string]>([
    ["the first root entry", sample(), "A"],
    ["a first child", sample(), "A1"],
    ["an unknown entry", sample(), "X"],
    ["a move past the maximum depth", siblingsAt(MAX_CHECKLIST_DEPTH), "Y"]
  ])("refuses %s", (_, items, id) => {
    expect(indentItem(items, id)).toBeUndefined()
  })
})

describe("outdentItem", () => {
  it.each<[string, string, string]>([
    ["a first child, which takes its following siblings", "A1", "A,A1[A1a,A2],B,C[C1]"],
    ["a last child, which takes nothing", "A2", "A[A1[A1a]],A2,B,C[C1]"],
    ["a deeper entry", "A1a", "A[A1,A1a,A2],B,C[C1]"],
    ["an only child", "C1", "A[A1[A1a],A2],B,C,C1"]
  ])("moves %s", (_, id, expected) => {
    expect(shape(outdentItem(sample(), id)!)).toBe(expected)
  })

  it("keeps the order of the shown rows", () => {
    const items = sample()
    const ids = (tree: readonly ChecklistItemData[]) => flattenVisible(tree).map(row => row.item.id)
    expect(ids(outdentItem(items, "A1")!)).toEqual(ids(items))
  })

  it("expands the entry only when it gets children", () => {
    const items = frozen([item("A", [item("A1", [item("A1a")], { collapsed: true }), item("A2")]), item("B", [item("B1", [], { collapsed: true })])])
    expect(findItem(outdentItem(items, "A1")!, "A1")!.collapsed).toBe(false)
    expect(findItem(outdentItem(items, "B1")!, "B1")!.collapsed).toBe(true)
  })

  it.each<[string, string]>([
    ["a root entry", "B"],
    ["an unknown entry", "X"]
  ])("refuses %s", (_, id) => {
    expect(outdentItem(sample(), id)).toBeUndefined()
  })
})

describe("moveItem", () => {
  it.each<[string, string, DropPosition, string]>([
    ["to the first child of another entry", "B", { parentId: "C", afterId: null }, "A[A1[A1a],A2],C[B,C1]"],
    ["after a nested sibling", "B", { parentId: "A", afterId: "A1" }, "A[A1[A1a],B,A2],C[C1]"],
    ["a subtree out to the root", "A1", { parentId: null, afterId: "B" }, "A[A2],B,A1[A1a],C[C1]"],
    ["to the start of the root", "C", { parentId: null, afterId: null }, "C[C1],A[A1[A1a],A2],B"],
    ["under a leaf", "C", { parentId: "B", afterId: null }, "A[A1[A1a],A2],B[C[C1]]"],
    ["back to its own place", "A2", { parentId: "A", afterId: "A1" }, "A[A1[A1a],A2],B,C[C1]"],
    ["into its own subtree: nothing changes", "A", { parentId: "A1", afterId: null }, "A[A1[A1a],A2],B,C[C1]"],
    ["under itself: nothing changes", "A", { parentId: "A", afterId: null }, "A[A1[A1a],A2],B,C[C1]"],
    ["after a sibling that isn't there: nothing changes", "B", { parentId: "C", afterId: "A2" }, "A[A1[A1a],A2],B,C[C1]"],
    ["under an unknown entry: nothing changes", "B", { parentId: "X", afterId: null }, "A[A1[A1a],A2],B,C[C1]"]
  ])("%s", (_, id, position, expected) => {
    expect(shape(moveItem(sample(), id, position))).toBe(expected)
  })

  it("expands a collapsed new parent", () => {
    const items = frozen([item("A", [item("A1")], { collapsed: true }), item("B")])
    const result = moveItem(items, "B", { parentId: "A", afterId: null })
    expect(shape(result)).toBe("A[B,A1]")
    expect(result[0]!.collapsed).toBe(false)
  })

  it("keeps the moved subtree's flags", () => {
    const items = frozen([item("A", [item("A1")], { checked: true, collapsed: true }), item("B")])
    const result = moveItem(items, "A", { parentId: "B", afterId: null })
    expect(findItem(result, "A")).toMatchObject({ checked: true, collapsed: true })
  })

  it("refuses a move that makes the tree too deep", () => {
    const items = frozen([chain(MAX_CHECKLIST_DEPTH - 1), item("B", [item("B1")])])
    expect(shape(moveItem(items, "B", { parentId: `D${MAX_CHECKLIST_DEPTH - 1}`, afterId: null }))).toBe(shape(items))
    expect(findItem(moveItem(items, "B1", { parentId: `D${MAX_CHECKLIST_DEPTH - 1}`, afterId: null }), `D${MAX_CHECKLIST_DEPTH - 1}`)!.children.at(0)!.id).toBe("B1")
  })
})

describe("projectDrop", () => {
  // The rows of A[A1[A1a],A2],B,C[C1] while B is dragged
  const rows = flattenVisible(sample()).filter(row => row.item.id !== "B")
  // A:0 A1:1 A1a:2 A2:1 C:0 C1:1

  it.each<[string, number, number, { depth: number } & DropPosition]>([
    ["the top always goes to the root", 0, 3, { depth: 0, parentId: null, afterId: null }],
    ["right below an entry it can become the first child", 1, 1, { depth: 1, parentId: "A", afterId: null }],
    ["it can't steal the next row's parent", 1, 0, { depth: 1, parentId: "A", afterId: null }],
    ["it is at most one level deeper than the previous row", 1, 5, { depth: 1, parentId: "A", afterId: null }],
    ["below a nested entry it can stay its child", 3, 2, { depth: 2, parentId: "A1", afterId: "A1a" }],
    ["or become the next sibling", 3, 1, { depth: 1, parentId: "A", afterId: "A1" }],
    ["between a subtree and the root it can go to any depth up to one deeper", 4, 0, { depth: 0, parentId: null, afterId: "A" }],
    ["deeper there it is the last child", 4, 1, { depth: 1, parentId: "A", afterId: "A2" }],
    ["at the end it can go out to the root", 6, -2, { depth: 0, parentId: null, afterId: "C" }],
    ["at the end it can stay nested", 6, 1, { depth: 1, parentId: "C", afterId: "C1" }]
  ])("%s", (_, gap, depth, expected) => {
    expect(projectDrop(rows, gap, depth, 1)).toEqual(expected)
  })

  it("puts an entry dropped below a collapsed one first among its hidden children", () => {
    const items = frozen([item("A", [item("A1")], { collapsed: true }), item("B")])
    const visible = flattenVisible(items).filter(row => row.item.id !== "B")
    expect(projectDrop(visible, 1, 1, 1)).toEqual({ depth: 1, parentId: "A", afterId: null })
  })

  it("keeps a deep subtree within the depth limit", () => {
    const deep = flattenVisible([chain(MAX_CHECKLIST_DEPTH)])
    // Below the deepest entry, a leaf could be its child, but a subtree of two levels can only be its sibling
    expect(projectDrop(deep, deep.length, 99, 1)!.depth).toBe(MAX_CHECKLIST_DEPTH - 1)
    expect(projectDrop(deep, deep.length, 99, 2)!.depth).toBe(MAX_CHECKLIST_DEPTH - 2)
  })

  it("refuses a gap where the subtree can't fit", () => {
    // Between D7 and D8 the entry must be at depth 7 (D8's parent can't change), which a two-level subtree can't reach
    const deep = flattenVisible([chain(MAX_CHECKLIST_DEPTH)])
    expect(projectDrop(deep, MAX_CHECKLIST_DEPTH - 1, 7, 2)).toBeUndefined()
  })

  it("applies with moveItem to the position the rows show", () => {
    const items = sample()
    const position = projectDrop(rows, 3, 2, 1)!
    expect(shape(moveItem(items, "B", position))).toBe("A[A1[A1a,B],A2],C[C1]")
  })
})
