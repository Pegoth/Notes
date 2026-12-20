import type { DashboardItemData } from "@/models/api.ts"

// #region Limits
// The server's limits (SyncService)
export const MAX_DASHBOARD_SIZE = 12
export const MAX_DASHBOARD_ITEMS = 10_000
export const MAX_ITEM_Y = 100_000
export const MAX_ITEM_HEIGHT = 100
// What a new dashboard starts with
export const DEFAULT_COLUMNS = 4
export const DEFAULT_ROWS = 3
// #endregion

/**
 * A dashboard's grid: how many cells fit across the page and in its visible height.
 */
export interface GridSize {
  columns: number
  rows: number
}

/**
 * One note's cells on a page; `x` and `y` count from 0, the top left.
 */
export interface Tile {
  noteId: string
  x: number
  y: number
  width: number
  height: number
}

/**
 * The key of an item: its page (null for the home page) and its note.
 */
export function itemKey(item: Pick<DashboardItemData, "page" | "noteId">) {
  return `${item.page ?? ""}/${item.noteId}`
}

export function dashboardItemsEqual(a: DashboardItemData | undefined, b: DashboardItemData | undefined) {
  return a === b || (!!a && !!b && a.page === b.page && a.noteId === b.noteId && a.x === b.x && a.y === b.y && a.width === b.width && a.height === b.height)
}

/**
 * Whether two item lists hold the same items, in any order.
 */
export function layoutsEqual(a: readonly DashboardItemData[], b: readonly DashboardItemData[]) {
  if (a.length !== b.length) {
    return false
  }

  const byKey = new Map(a.map(item => [itemKey(item), item]))
  return b.every(item => dashboardItemsEqual(byKey.get(itemKey(item)), item))
}

/**
 * Clamps a typed size into 1–12.
 */
export function clampSize(value: number) {
  return Math.min(MAX_DASHBOARD_SIZE, Math.max(1, Math.round(Number.isFinite(value) ? value : 1)))
}

/**
 * Moves the items of another grid size to `to` in proportion: x and width by the columns, y and height by the rows, rounded, at least one cell and
 * inside the columns. Overlaps that rounding makes are left to the grid, which pushes overlapping cards down.
 */
export function scaleItems<T extends DashboardItemData>(items: readonly T[], from: GridSize, to: GridSize): T[] {
  if (from.columns === to.columns && from.rows === to.rows) {
    return [...items]
  }

  const across = to.columns / from.columns
  const down = to.rows / from.rows
  return items.map(item => {
    const width = Math.min(to.columns, Math.max(1, Math.round(item.width * across)))
    const x = Math.min(to.columns - width, Math.max(0, Math.round(item.x * across)))
    const height = Math.min(MAX_ITEM_HEIGHT, Math.max(1, Math.round(item.height * down)))
    const y = Math.min(MAX_ITEM_Y, Math.max(0, Math.round(item.y * down)))
    return { ...item, x, y, width, height }
  })
}

/**
 * The tiles of one page: the stored ones of the notes shown there, made to fit the columns, then the notes without one, each in the first free cell
 * (row by row from the top), in the order given. Stored tiles keep their place; one that overlaps an earlier tile goes below it.
 * @param stored The page's items.
 * @param noteIds The notes the page shows, in their usual order.
 */
export function pageTiles(stored: readonly DashboardItemData[], noteIds: readonly string[], columns: number): Tile[] {
  const shown = new Set(noteIds)
  const byNote = new Map(stored.filter(item => shown.has(item.noteId)).map(item => [item.noteId, item]))
  const placed = [...byNote.values()]
    .map(({ noteId, x, y, width, height }) => {
      const w = Math.min(columns, Math.max(1, width))
      return { noteId, x: Math.min(columns - w, Math.max(0, x)), y: Math.max(0, y), width: w, height: Math.max(1, height) }
    })
    .toSorted((a, b) => a.y - b.y || a.x - b.x)

  const grid = new Occupancy(columns)
  const tiles: Tile[] = []
  for (const tile of placed) {
    while (!grid.isFree(tile)) {
      tile.y++
    }

    grid.take(tile)
    tiles.push(tile)
  }

  for (const noteId of noteIds) {
    if (byNote.has(noteId)) {
      continue
    }

    const tile = grid.firstFree(noteId)
    grid.take(tile)
    tiles.push(tile)
  }

  return tiles
}

/**
 * The items to store for a page after it was arranged: its tiles, and the other pages' items unchanged.
 */
export function replacePage(items: readonly DashboardItemData[], page: string | null, tiles: readonly Tile[]): DashboardItemData[] {
  return [
    ...items.filter(item => item.page !== page),
    ...tiles.map(({ noteId, x, y, width, height }) => ({ page, noteId, x, y, width, height }))
  ]
}

/**
 * Which cells are taken, row by row.
 */
class Occupancy {
  private readonly rows: boolean[][] = []

  constructor(private readonly columns: number) {}

  isFree(tile: Omit<Tile, "noteId">) {
    for (let y = tile.y; y < tile.y + tile.height; y++) {
      for (let x = tile.x; x < tile.x + tile.width; x++) {
        if (this.rows[y]?.[x]) {
          return false
        }
      }
    }

    return true
  }

  take(tile: Omit<Tile, "noteId">) {
    for (let y = tile.y; y < tile.y + tile.height; y++) {
      const row = (this.rows[y] ??= Array.from({ length: this.columns }, () => false))
      for (let x = tile.x; x < tile.x + tile.width; x++) {
        row[x] = true
      }
    }
  }

  firstFree(noteId: string): Tile {
    for (let y = 0; ; y++) {
      for (let x = 0; x < this.columns; x++) {
        if (!this.rows[y]?.[x]) {
          return { noteId, x, y, width: 1, height: 1 }
        }
      }
    }
  }
}
