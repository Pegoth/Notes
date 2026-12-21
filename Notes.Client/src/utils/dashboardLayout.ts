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
 * One note's cells on a page; `x` and `y` count from 0, the top left. In the drawer it keeps the note's last size on the grid, and `y` means nothing.
 */
export interface Tile {
  noteId: string
  x: number
  y: number
  width: number
  height: number
}

/**
 * Where a page's notes are: on the grid, or in the drawer, in its order.
 */
export interface PageLayout {
  grid: Tile[]
  drawer: Tile[]
}

/**
 * The key of an item: its page (null for the home page) and its note.
 */
export function itemKey(item: Pick<DashboardItemData, "page" | "noteId">) {
  return `${item.page ?? ""}/${item.noteId}`
}

export function dashboardItemsEqual(a: DashboardItemData | undefined, b: DashboardItemData | undefined) {
  return a === b || (!!a && !!b && a.page === b.page && a.noteId === b.noteId && a.inDrawer === b.inDrawer && a.x === b.x && a.y === b.y &&
    a.width === b.width && a.height === b.height)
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
 * inside the columns. Overlaps that rounding makes are left to the grid, which pushes overlapping cards down. The drawer's items keep their place (y).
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
    const y = item.inDrawer ? item.y : Math.min(MAX_ITEM_Y, Math.max(0, Math.round(item.y * down)))
    return { ...item, x, y, width, height }
  })
}

/**
 * Where the notes shown on a page are, made to fit the columns. The grid has the stored tiles in their places; one that overlaps an earlier tile goes
 * below it. The drawer has the notes without an item first (new notes wait there), in the order given, then its own items by their place.
 * @param stored The page's items.
 * @param noteIds The notes the page shows, in their usual order.
 */
export function pageLayout(stored: readonly DashboardItemData[], noteIds: readonly string[], columns: number): PageLayout {
  const order = new Map(noteIds.map((noteId, index) => [noteId, index]))
  const byNote = new Map(stored.filter(item => order.has(item.noteId)).map(item => [item.noteId, item]))
  const fit = ({ noteId, x, y, width, height }: DashboardItemData): Tile => {
    const w = Math.min(columns, Math.max(1, width))
    return { noteId, x: Math.min(columns - w, Math.max(0, x)), y: Math.max(0, y), width: w, height: Math.min(MAX_ITEM_HEIGHT, Math.max(1, height)) }
  }

  const grid = new Occupancy(columns)
  const tiles: Tile[] = []
  for (const tile of [...byNote.values()].filter(item => !item.inDrawer).map(item => fit(item)).toSorted((a, b) => a.y - b.y || a.x - b.x)) {
    while (!grid.isFree(tile)) {
      tile.y++
    }

    grid.take(tile)
    tiles.push(tile)
  }

  const waiting = noteIds.filter(noteId => !byNote.has(noteId)).map(noteId => ({ noteId, x: 0, y: 0, width: 1, height: 1 }))
  const drawer = [...byNote.values()]
    .filter(item => item.inDrawer)
    .toSorted((a, b) => a.y - b.y || order.get(a.noteId)! - order.get(b.noteId)!)
    .map(item => fit(item))
  return { grid: tiles, drawer: [...waiting, ...drawer] }
}

/**
 * Puts a tile on the grid where it is, and moves the tiles it overlaps down as far as they must go, and those they then overlap.
 */
export function placeTile(grid: readonly Tile[], tile: Tile, columns: number): Tile[] {
  const taken = new Occupancy(columns)
  taken.take(tile)
  const others = grid
    .filter(other => other.noteId !== tile.noteId)
    .map(other => ({ ...other }))
    .toSorted((a, b) => a.y - b.y || a.x - b.x)
  for (const other of others) {
    while (!taken.isFree(other)) {
      other.y++
    }

    taken.take(other)
  }

  return [...others, { ...tile }]
}

/**
 * The first place for a tile of this size, row by row from the top, where it overlaps nothing.
 */
export function firstFit(grid: readonly Tile[], width: number, height: number, columns: number): { x: number, y: number } {
  const taken = new Occupancy(columns)
  for (const tile of grid) {
    taken.take(tile)
  }

  const w = Math.min(columns, Math.max(1, width))
  for (let y = 0; ; y++) {
    for (let x = 0; x + w <= columns; x++) {
      if (taken.isFree({ x, y, width: w, height })) {
        return { x, y }
      }
    }
  }
}

/**
 * The items to store for a page after it was arranged: its grid tiles, its drawer in order (`y` its place), and the other pages' items unchanged.
 */
export function replacePage(items: readonly DashboardItemData[], page: string | null, layout: PageLayout): DashboardItemData[] {
  return [
    ...items.filter(item => item.page !== page),
    ...layout.grid.map(({ noteId, x, y, width, height }) => ({ page, noteId, inDrawer: false, x, y, width, height })),
    ...layout.drawer.map(({ noteId, x, width, height }, index) => ({ page, noteId, inDrawer: true, x, y: index, width, height }))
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
}
