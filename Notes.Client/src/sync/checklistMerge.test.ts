import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { MAX_CHECKLIST_ITEMS, treeDepth } from "@/utils/checklistTree.ts"
import { mergeChecklist } from "./checklistMerge.ts"

// An entry whose text is its id unless given
function item(id: string, children: ChecklistItemData[] = [], fields: Partial<ChecklistItemData> = {}): ChecklistItemData {
  return { id, text: id, checked: false, collapsed: false, children, ...fields }
}

// The structure as "A(B,C),D"
function shape(items: readonly ChecklistItemData[]): string {
  return items.map(i => i.children.length > 0 ? `${i.id}(${shape(i.children)})` : i.id).join(",")
}

function find(items: readonly ChecklistItemData[], id: string): ChecklistItemData | undefined {
  for (const i of items) {
    if (i.id === id) {
      return i
    }
    const found = find(i.children, id)
    if (found) {
      return found
    }
  }

  return undefined
}

function merge(base: ChecklistItemData[], local: ChecklistItemData[], server: ChecklistItemData[]) {
  const result = mergeChecklist(base, local, server)
  expect(result.ok).toBe(true)
  return result.items
}

describe("mergeChecklist", () => {
  const abc = [item("A"), item("B"), item("C")]

  describe("entries", () => {
    it("keeps additions from both sides at their places", () => {
      const result = merge(abc, [item("A"), item("L"), item("B"), item("C")], [item("A"), item("B"), item("C"), item("S")])
      expect(shape(result)).toBe("A,L,B,C,S")
    })

    it("puts the local addition first when both sides add at the same place", () => {
      const result = merge(abc, [item("A"), item("L"), item("B"), item("C")], [item("A"), item("S"), item("B"), item("C")])
      expect(shape(result)).toBe("A,L,S,B,C")
    })

    it("drops an entry deleted on one side and unchanged on the other", () => {
      expect(shape(merge(abc, [item("A"), item("C")], abc))).toBe("A,C")
      expect(shape(merge(abc, abc, [item("A"), item("C")]))).toBe("A,C")
    })

    it("keeps an entry the server deleted but local edited, at its local place", () => {
      const result = merge(abc, [item("A"), item("B", [], { text: "B2" }), item("C")], [item("A"), item("C")])
      expect(shape(result)).toBe("A,B,C")
      expect(find(result, "B")!.text).toBe("B2")
    })

    it("keeps an entry local deleted but the server edited", () => {
      const result = merge(abc, [item("A"), item("C")], [item("A"), item("B", [], { checked: true }), item("C")])
      expect(shape(result)).toBe("A,B,C")
      expect(find(result, "B")!.checked).toBe(true)
    })

    it("drops an entry deleted on both sides", () => {
      expect(shape(merge(abc, [item("A"), item("C")], [item("A"), item("C"), item("D")]))).toBe("A,C,D")
    })
  })

  describe("fields", () => {
    it("takes each changed field from its side", () => {
      const result = merge(abc, [item("A", [], { text: "A2" }), item("B"), item("C")], [item("A", [], { checked: true }), item("B"), item("C")])
      expect(find(result, "A")).toMatchObject({ text: "A2", checked: true, collapsed: false })
    })

    it("lets local win when both changed the same field", () => {
      const result = merge(abc, [item("A", [], { text: "local" }), item("B"), item("C")], [item("A", [], { text: "server" }), item("B"), item("C")])
      expect(find(result, "A")!.text).toBe("local")
    })

    it("merges the collapsed flag like the other fields", () => {
      const base = [item("A", [item("A1")])]
      const result = merge(base, [item("A", [item("A1")], { collapsed: true })], [item("A", [item("A1", [], { checked: true })])])
      expect(find(result, "A")!.collapsed).toBe(true)
      expect(find(result, "A1")!.checked).toBe(true)
    })

    it("takes the server's collapsed flag when local didn't change it", () => {
      const base = [item("A", [item("A1")])]
      const result = merge(base, [item("A", [item("A1")], { text: "local" })], [item("A", [item("A1")], { collapsed: true })])
      expect(find(result, "A")).toMatchObject({ text: "local", collapsed: true })
    })

    it("keeps a local expand while the server ticked the entry", () => {
      const base = [item("A", [item("A1")], { collapsed: true })]
      const result = merge(base, [item("A", [item("A1")])], [item("A", [item("A1")], { collapsed: true, checked: true })])
      expect(find(result, "A")).toMatchObject({ collapsed: false, checked: true })
    })

    it("lets local win for an entry added on both sides without a base", () => {
      const result = merge([], [item("A", [], { text: "local" })], [item("A", [], { text: "server" })])
      expect(find(result, "A")!.text).toBe("local")
    })
  })

  describe("order", () => {
    it("keeps a local move and the server's addition", () => {
      const result = merge(abc, [item("C"), item("A"), item("B")], [item("A"), item("B"), item("C"), item("D")])
      expect(shape(result)).toBe("C,A,B,D")
    })

    it("keeps the server's reorder when local only inserted", () => {
      const result = merge(abc, [item("A"), item("N"), item("B"), item("C")], [item("C"), item("B"), item("A")])
      expect(shape(result)).toBe("C,B,A,N")
    })

    it("combines a local move with a server reorder", () => {
      const result = merge(abc, [item("C"), item("A"), item("B")], [item("C"), item("B"), item("A")])
      expect(shape(result)).toBe("C,B,A")
    })

    it("keeps a local indent and the server's edit of the moved entry", () => {
      const result = merge(abc, [item("A", [item("B")]), item("C")], [item("A"), item("B", [], { text: "B2" }), item("C")])
      expect(shape(result)).toBe("A(B),C")
      expect(find(result, "B")!.text).toBe("B2")
    })

    it("moves the subtree with its entry", () => {
      const base = [item("A", [item("A1"), item("A2")]), item("B")]
      const result = merge(base, [item("B"), item("A", [item("A1"), item("A2")])], [item("A", [item("A1"), item("A2"), item("A3")]), item("B")])
      expect(shape(result)).toBe("B,A(A1,A2,A3)")
    })

    it("keeps the server's parent when a move would create a cycle", () => {
      const base = [item("A"), item("B")]
      const result = merge(base, [item("B", [item("A")])], [item("A", [item("B")])])
      expect(shape(result)).toBe("A(B)")
    })
  })

  describe("orphans", () => {
    it("moves a local child of a parent the server deleted to the parent's place", () => {
      const base = [item("X"), item("P", [item("C1")]), item("Y")]
      const result = merge(base, [item("X"), item("P", [item("C1"), item("C2")]), item("Y")], [item("X"), item("Y")])
      expect(shape(result)).toBe("X,C2,Y")
    })

    it("keeps a server child of a parent local removed, next to its former siblings", () => {
      const base = [item("P", [item("C1"), item("C2")])]
      const result = merge(base, [item("C1"), item("C2")], [item("P", [item("C1"), item("C2"), item("C3")])])
      expect(shape(result)).toBe("C1,C2,C3")
    })
  })

  describe("limits", () => {
    it("moves entries deeper than the limit up, after their ancestor", () => {
      // A > B > C > D and E > F > G > H; local moves E under D, the server adds I under H
      const chain = (ids: string[], tail: ChecklistItemData[] = []): ChecklistItemData[] =>
        ids.length === 0 ? tail : [item(ids[0]!, chain(ids.slice(1), tail))]
      const base = [...chain(["A", "B", "C", "D"]), ...chain(["E", "F", "G", "H"])]
      const local = chain(["A", "B", "C", "D"], chain(["E", "F", "G", "H"]))
      const server = [...chain(["A", "B", "C", "D"]), ...chain(["E", "F", "G", "H", "I"])]

      const result = merge(base, local, server)
      expect(treeDepth(result)).toBe(8)
      expect(shape(result)).toBe("A(B(C(D(E(F(G(H,I)))))))")
    })

    it("reports a result with too many entries", () => {
      const local = Array.from({ length: 1000 }, (_, i) => item(`L${i}`))
      const server = Array.from({ length: MAX_CHECKLIST_ITEMS - 999 }, (_, i) => item(`S${i}`))
      expect(mergeChecklist([], local, server).ok).toBe(false)
    })
  })
})
