import type { DashboardItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { clampSize, firstFit, layoutsEqual, pageLayout, placeTile, replacePage, scaleItems, type Tile } from "./dashboardLayout.ts"

function tile(noteId: string, x = 0, y = 0, width = 1, height = 1, page: string | null = null, inDrawer = false): DashboardItemData {
  return { page, noteId, inDrawer, x, y, width, height }
}

function drawn(noteId: string, place: number, x = 0, width = 1, height = 1) {
  return tile(noteId, x, place, width, height, null, true)
}

function cells(noteId: string, x = 0, y = 0, width = 1, height = 1): Tile {
  return { noteId, x, y, width, height }
}

const shape = (tiles: Tile[]) => tiles.map(({ noteId, x, y, width, height }) => `${noteId}@${x},${y} ${width}x${height}`)
const sizes = (tiles: Tile[]) => tiles.map(({ noteId, x, width, height }) => `${noteId}@${x} ${width}x${height}`)

describe("pageLayout", () => {
  it.each([
    ["puts the notes without an item in the drawer, in the order given", [], ["a", "b", "c"], 4, [], ["a@0 1x1", "b@0 1x1", "c@0 1x1"]],
    ["keeps the gaps the stored tiles leave", [tile("a", 1, 2, 2, 2)], ["a"], 4, ["a@1,2 2x2"], []],
    ["leaves out the items of notes the page doesn't show", [tile("gone", 0), tile("a", 2), drawn("gone too", 0)], ["a"], 4, ["a@2,0 1x1"], []],
    ["moves an overlapping tile below the earlier one", [tile("a", 0, 0, 2, 2), tile("b", 1, 1)], ["a", "b"], 4, ["a@0,0 2x2", "b@1,2 1x1"], []],
    ["fits tiles into fewer columns", [tile("a", 3, 0, 3)], ["a"], 2, ["a@0,0 2x1"], []],
    ["orders the drawer by place, after the notes without an item", [drawn("a", 5), drawn("b", 1, 2, 2, 3), tile("c")], ["a", "b", "c", "d"], 4, ["c@0,0 1x1"], ["d@0 1x1", "b@2 2x3", "a@0 1x1"]],
    ["keeps the usual order for equal places", [drawn("b", 0), drawn("a", 0)], ["a", "b"], 4, [], ["a@0 1x1", "b@0 1x1"]],
    ["fits the drawer's sizes into fewer columns", [drawn("a", 0, 2, 3)], ["a"], 2, [], ["a@0 2x1"]]
  ])("%s", (_, stored, noteIds, columns, grid, drawer) => {
    const layout = pageLayout(stored, noteIds, columns)
    expect(shape(layout.grid)).toEqual(grid)
    expect(sizes(layout.drawer)).toEqual(drawer)
  })
})

describe("placeTile", () => {
  it.each([
    ["leaves the others where they are when it fits", [cells("a"), cells("b", 2)], cells("c", 1), ["a@0,0 1x1", "b@2,0 1x1", "c@1,0 1x1"]],
    ["moves the tiles it overlaps down", [cells("a"), cells("b", 1)], cells("c", 0, 0, 2), ["a@0,1 1x1", "b@1,1 1x1", "c@0,0 2x1"]],
    ["moves further down what those then overlap", [cells("a"), cells("b", 0, 1)], cells("c", 0, 0, 1, 2), ["a@0,2 1x1", "b@0,3 1x1", "c@0,0 1x2"]],
    ["replaces the tile's own old place", [cells("a"), cells("c", 3, 3)], cells("c", 1), ["a@0,0 1x1", "c@1,0 1x1"]]
  ])("%s", (_, grid, placed, expected) => {
    expect(shape(placeTile(grid, placed, 4))).toEqual(expected)
  })
})

describe("firstFit", () => {
  it.each([
    ["the top left of an empty grid", [], 2, 2, { x: 0, y: 0 }],
    ["the first gap that is wide enough", [cells("a"), cells("b", 3)], 2, 1, { x: 1, y: 0 }],
    ["the next row when no gap is wide enough", [cells("a", 1), cells("b", 3)], 2, 1, { x: 0, y: 1 }],
    ["below a tile that is in the way", [cells("a", 1, 0, 1, 2)], 3, 1, { x: 0, y: 2 }],
    ["at most the columns wide", [], 9, 1, { x: 0, y: 0 }]
  ])("%s", (_, grid, width, height, expected) => {
    expect(firstFit(grid, width, height, 4)).toEqual(expected)
  })
})

describe("scaleItems", () => {
  it.each([
    ["keeps the same size", { columns: 4, rows: 3 }, [tile("a", 1, 2, 2, 1)], ["a@1,2 2x1"]],
    ["doubles", { columns: 8, rows: 6 }, [tile("a", 1, 2, 2, 1)], ["a@2,4 4x2"]],
    ["keeps one cell at least", { columns: 1, rows: 1 }, [tile("a", 3, 2, 1, 1)], ["a@0,1 1x1"]],
    ["stays inside the columns", { columns: 3, rows: 3 }, [tile("a", 3, 0, 1, 1)], ["a@2,0 1x1"]],
    ["keeps the drawer's places", { columns: 8, rows: 6 }, [drawn("a", 3, 1, 2, 1)], ["a@2,3 4x2"]]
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
    expect(layoutsEqual([tile("a")], [drawn("a", 0)])).toBe(false)
  })
})

describe("replacePage", () => {
  it("replaces one page's items and keeps the others", () => {
    const items = [tile("a"), tile("b", 1), tile("a", 0, 0, 1, 1, "g")]
    expect(replacePage(items, null, { grid: [cells("c", 2)], drawer: [] })).toEqual([tile("a", 0, 0, 1, 1, "g"), tile("c", 2)])
  })

  it("numbers the drawer's places in its order and keeps their sizes", () => {
    const drawer = [cells("b", 1, 7, 2, 3), cells("a")]
    expect(replacePage([drawn("a", 4)], null, { grid: [], drawer })).toEqual([drawn("b", 0, 1, 2, 3), drawn("a", 1)])
  })
})

describe("clampSize", () => {
  it.each([[0, 1], [5, 5], [13, 12], [2.6, 3], [Number.NaN, 1]])("%d → %d", (value, expected) => {
    expect(clampSize(value)).toBe(expected)
  })
})
