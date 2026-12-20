import type { DashboardItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { clampSize, layoutsEqual, pageTiles, replacePage, scaleItems } from "./dashboardLayout.ts"

function tile(noteId: string, x = 0, y = 0, width = 1, height = 1, page: string | null = null): DashboardItemData {
  return { page, noteId, x, y, width, height }
}

const shape = (tiles: { noteId: string, x: number, y: number, width: number, height: number }[]) => tiles.map(({ noteId, x, y, width, height }) => `${noteId}@${x},${y} ${width}x${height}`)

describe("pageTiles", () => {
  it.each([
    ["places notes without a tile in the first free cells, row by row", [], ["a", "b", "c", "d", "e"], 4, ["a@0,0 1x1", "b@1,0 1x1", "c@2,0 1x1", "d@3,0 1x1", "e@0,1 1x1"]],
    ["fills the gaps the stored tiles leave", [tile("a", 1, 0, 2, 2)], ["a", "b", "c", "d"], 4, ["a@1,0 2x2", "b@0,0 1x1", "c@3,0 1x1", "d@0,1 1x1"]],
    ["leaves out the tiles of notes the page doesn't show", [tile("gone", 0), tile("a", 2)], ["a", "b"], 4, ["a@2,0 1x1", "b@0,0 1x1"]],
    ["moves an overlapping tile below the earlier one", [tile("a", 0, 0, 2, 2), tile("b", 1, 1)], ["a", "b"], 4, ["a@0,0 2x2", "b@1,2 1x1"]],
    ["fits tiles into fewer columns", [tile("a", 3, 0, 3)], ["a"], 2, ["a@0,0 2x1"]]
  ])("%s", (_, stored, noteIds, columns, expected) => {
    expect(shape(pageTiles(stored, noteIds, columns))).toEqual(expected)
  })
})

describe("scaleItems", () => {
  it.each([
    ["keeps the same size", { columns: 4, rows: 3 }, [tile("a", 1, 2, 2, 1)], ["a@1,2 2x1"]],
    ["doubles", { columns: 8, rows: 6 }, [tile("a", 1, 2, 2, 1)], ["a@2,4 4x2"]],
    ["keeps one cell at least", { columns: 1, rows: 1 }, [tile("a", 3, 2, 1, 1)], ["a@0,1 1x1"]],
    ["stays inside the columns", { columns: 3, rows: 3 }, [tile("a", 3, 0, 1, 1)], ["a@2,0 1x1"]]
  ])("%s", (_, to, items, expected) => {
    expect(shape(scaleItems(items, { columns: 4, rows: 3 }, to))).toEqual(expected)
  })
})

describe("layoutsEqual", () => {
  it("compares items in any order", () => {
    expect(layoutsEqual([tile("a"), tile("b", 1)], [tile("b", 1), tile("a")])).toBe(true)
    expect(layoutsEqual([tile("a")], [tile("a", 1)])).toBe(false)
    expect(layoutsEqual([tile("a")], [tile("a", 0, 0, 1, 1, "g")])).toBe(false)
    expect(layoutsEqual([tile("a")], [tile("a"), tile("b")])).toBe(false)
  })
})

describe("replacePage", () => {
  it("replaces one page's items and keeps the others", () => {
    const items = [tile("a"), tile("b", 1), tile("a", 0, 0, 1, 1, "g")]
    expect(replacePage(items, null, [{ noteId: "c", x: 2, y: 0, width: 1, height: 1 }])).toEqual([tile("a", 0, 0, 1, 1, "g"), tile("c", 2)])
  })
})

describe("clampSize", () => {
  it.each([[0, 1], [5, 5], [13, 12], [2.6, 3], [Number.NaN, 1]])("%d → %d", (value, expected) => {
    expect(clampSize(value)).toBe(expected)
  })
})
