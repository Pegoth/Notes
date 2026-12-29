import { diffIndices } from "node-diff3"
import { isCovered, isMark, joinedRows, joinTable, mergeFinder, readTypedRow, type RowOptions, type TableAlign, tableRuler, tableTag, type TypedRow, writeRow } from "@/utils/tableFormat.ts"
import { findTables, type TablePlace } from "@/utils/textFormat.ts"

/**
 * What mergeText does where its merge by line finds a conflict, or isn't enough: tick boxes and tables merge in smaller pieces than lines.
 * - A tick box is a value of its own, so a box ticked on one side stays ticked when the other side changes the text around it, or ticks the box on the next line.
 * - A table merges row by row and cell by cell: changes of different cells, and rows added on both sides, are all kept, and a changed row survives being deleted on the other side.
 * - A merged cell keeps the rows and columns that it had on its side. Where the other side's changes would give it others, the versions can't be merged.
 * - The rest merges by line, as before: different changes of the same or adjacent lines are a conflict.
 */

// Every box counts, also in code or after a backslash: there it is only text, and merging it on its own does no harm
const TICK = /\[[ x]\]/gi
const untick = (text: string) => text.replaceAll(TICK, "[ ]")

// #region Alignment of two versions
interface Hunk {
  start: number
  length: number
  otherStart: number
  otherLength: number
}

// Where two lists of keys differ
function findHunks(base: readonly string[], other: readonly string[]): Hunk[] {
  return diffIndices([...base], [...other]).map(({ buffer1, buffer2 }) => ({ start: buffer1[0], length: buffer1[1], otherStart: buffer2[0], otherLength: buffer2[1] }))
}

/**
 * Pairs the items of two lists so that their order stays and the pairs together have the highest score.
 * @returns Undefined when there are too many to compare.
 */
function pairInOrder(first: number, second: number, score: (a: number, b: number) => number): [number, number][] | undefined {
  if (first * second > 250_000) {
    return undefined
  }

  // The best scores for the items from a and from b on
  const best = Array.from({ length: first + 1 }, () => Array.from({ length: second + 1 }, () => 0))
  for (let a = first - 1; a >= 0; a--) {
    for (let b = second - 1; b >= 0; b--) {
      const value = score(a, b)
      best[a]![b] = Math.max(best[a + 1]![b]!, best[a]![b + 1]!, value > 0 ? value + best[a + 1]![b + 1]! : 0)
    }
  }

  const pairs: [number, number][] = []
  for (let a = 0, b = 0; a < first && b < second;) {
    const value = score(a, b)
    if (value > 0 && best[a]![b] === value + best[a + 1]![b + 1]!) {
      pairs.push([a++, b++])
    } else if (best[a]![b] === best[a + 1]![b]) {
      a++
    } else {
      b++
    }
  }

  return pairs
}
// #endregion

// #region Pieces of text
/**
 * Merges a line, or a cell, in which the two sides changed different things: the text, or some of the tick boxes.
 * @returns Undefined when both changed the text, or when it isn't clear which box is which.
 */
function mergePiece(base: string, local: string, server: string): string | undefined {
  if (local === server || server === base) {
    return local
  }
  if (local === base) {
    return server
  }

  const [plainBase, plainLocal, plainServer] = [untick(base), untick(local), untick(server)]
  const text = plainLocal === plainBase || plainLocal === plainServer ? server : (plainServer === plainBase ? local : undefined)
  const [baseTicks, localTicks, serverTicks] = [base.match(TICK) ?? [], local.match(TICK) ?? [], server.match(TICK) ?? []]
  if (text === undefined || localTicks.length !== baseTicks.length || serverTicks.length !== baseTicks.length) {
    return undefined
  }

  let index = 0
  return text.replaceAll(TICK, () => {
    const tick = untick(localTicks[index]!) === localTicks[index] ? "[ ]" : "[x]"
    const [before, after] = [untick(baseTicks[index]!) === baseTicks[index] ? "[ ]" : "[x]", serverTicks[index]!]
    index++
    return tick === before ? after : tick
  })
}
// #endregion

// #region Tables
interface Row extends TypedRow {
  line: boolean
  // A merged cell joins it to the row above
  joined: boolean
  // For the comparison with other versions: the cells without the spaces around them and the state of their boxes
  key: string
}

interface Table {
  text: string
  place: TablePlace
  open: string
  close: string
  header?: Row
  rows: Row[]
  columns: number
  // The merged cell that a place of a row belongs to, with the row it starts in
  mergeAt: (row: Row, column: number) => { row: Row, column: number, isCovered: boolean } | undefined
}

function toTable(text: string, place: TablePlace): Table {
  const { source } = place
  const joined = joinedRows(source.merges)
  const rows = source.rows.map((row, index): Row => {
    const typed = readTypedRow(text, row)
    return { ...typed, line: row.line, joined: joined.has(index), key: untick(typed.cells.join("\n")) }
  })
  const own = text.slice(place.start, place.end)
  const find = mergeFinder(source.merges)
  const indexes = new Map(rows.map((row, index) => [row, index]))
  return {
    text: own,
    place,
    open: own.slice(0, own.indexOf("\n")),
    close: own.slice(own.lastIndexOf("\n") + 1),
    header: source.header ? rows[0] : undefined,
    rows: source.header ? rows.slice(1) : rows,
    columns: rows.reduce((most, row) => Math.max(most, row.cells.length), 0),
    mergeAt: (row, column) => {
      const index = indexes.get(row)!
      const merge = find(index, column)
      return merge && { row: rows[merge.row]!, column: merge.column, isCovered: isCovered(merge, index, column) }
    }
  }
}

/**
 * Whether columns were added, deleted or moved, as far as it shows: a column that was replaced looks like one with other texts.
 */
function hasOtherColumns(base: Table, side: Table): boolean {
  if (base.columns !== side.columns) {
    return true
  }

  // The same columns in another order: by their headers, or by all their cells
  const byHeader = base.header !== undefined && side.header !== undefined
  if (!byHeader && base.rows.length !== side.rows.length) {
    return false
  }

  const columnsOf = (table: Table) => Array.from({ length: table.columns }, (_, column) => (byHeader ? [table.header!] : table.rows).map(row => row.cells[column] ?? "").join("\n"))
  const [before, after] = [columnsOf(base), columnsOf(side)]
  return before.join("\n\n") !== after.join("\n\n") && before.toSorted().join("\n\n") === after.toSorted().join("\n\n")
}

/**
 * A row of the merged table, with its versions. Without a base it was added.
 */
interface MergedRow {
  base?: Row
  local?: Row
  server?: Row
}

const sameCells = (row: Row, cells: readonly string[]) => row.cells.join("\n") === cells.join("\n")

/**
 * Finds the rows of the base in another version: the same ones, moved ones, and changed ones.
 * @returns For each row of the version its place in the base, or undefined for an added row; `moved` has those that changed their order.
 */
function matchRows(base: readonly Row[], side: readonly Row[]): { places: (number | undefined)[], moved: Set<number> } | undefined {
  const places: (number | undefined)[] = Array.from({ length: side.length })
  const moved = new Set<number>()
  const hunks = findHunks(base.map(row => row.key), side.map(row => row.key))

  let position = 0
  let offset = 0
  for (const hunk of [...hunks, { start: base.length, length: 0, otherStart: side.length, otherLength: 0 }]) {
    for (; position < hunk.start; position++) {
      places[position + offset] = position
    }

    position = hunk.start + hunk.length
    offset = hunk.otherStart + hunk.otherLength - position
  }

  // A row that is gone at one place and there at another was moved, if there is only one like it
  const range = (start: number, length: number) => Array.from({ length }, (_, index) => start + index)
  const count = (rows: readonly Row[], indexes: readonly number[]) => {
    const counts = new Map<string, number[]>()
    for (const index of indexes) {
      const { key } = rows[index]!
      counts.set(key, [...counts.get(key) ?? [], index].slice(0, 2))
    }

    return counts
  }
  const gone = count(base, hunks.flatMap(hunk => range(hunk.start, hunk.length)))
  const found = new Set<number>()
  for (const [key, added] of count(side, hunks.flatMap(hunk => range(hunk.otherStart, hunk.otherLength)))) {
    const from = gone.get(key)
    if (from?.length === 1 && added.length === 1) {
      places[added[0]!] = from[0]!
      moved.add(added[0]!)
      found.add(from[0]!)
    }
  }

  // The others in the same place are changed rows: one by one when there are as many as before, otherwise those that still have a cell in common
  for (const hunk of hunks) {
    const before = range(hunk.start, hunk.length).filter(index => !found.has(index))
    const after = range(hunk.otherStart, hunk.otherLength).filter(index => !moved.has(index))
    const pairs = before.length === after.length
      ? before.map((_, index): [number, number] => [index, index])
      : pairInOrder(before.length, after.length, (a, b) => {
          const { cells } = side[after[b]!]!
          return base[before[a]!]!.cells.filter((cell, column) => cell !== "" && !isMark(cell) && cells[column] !== undefined && untick(cell) === untick(cells[column])).length
        })
    if (!pairs) {
      return undefined
    }

    for (const [a, b] of pairs) {
      places[after[b]!] = before[a]!
    }
  }

  return { places, moved }
}

/**
 * The merged rows in their order: the server's, with those added or moved here after the row they follow here. Undefined when there are too many changes to compare.
 */
function orderRows(base: readonly Row[], local: readonly Row[], server: readonly Row[]): MergedRow[] | undefined {
  const localMatch = matchRows(base, local)
  const serverMatch = matchRows(base, server)
  if (!localMatch || !serverMatch) {
    return undefined
  }

  const known = base.map((row): MergedRow => ({ base: row }))
  const localRows = local.map((row, index): MergedRow => {
    const place = localMatch.places[index]
    return Object.assign(place === undefined ? {} : known[place]!, { local: row })
  })
  const serverRows = server.map((row, index): MergedRow => {
    const place = serverMatch.places[index]
    return Object.assign(place === undefined ? {} : known[place]!, { server: row })
  })

  // A row that one side deleted stays when the other one changed it
  const survives = (row: MergedRow) => !row.base || (row.local && row.server) || !sameCells(row.base, (row.local ?? row.server)!.cells)
  const moved = new Set([...localMatch.moved].map(index => localRows[index]!))
  const order = serverRows.filter(row => survives(row) && !moved.has(row))
  const placed = new Set(order)
  let previous: MergedRow | undefined
  for (const row of localRows) {
    if (!survives(row)) {
      continue
    }

    if (!placed.has(row)) {
      // Rows added at the same place: the server's come first, and one that both added is there once. Only a row that belongs to the merged cell above stays below it.
      let at = previous ? order.indexOf(previous) + 1 : 0
      let same: MergedRow | undefined
      while (order[at] && !order[at]!.base && !order[at]!.local && !same && (!row.local!.joined || order[at]!.server!.joined)) {
        same = !row.base && sameCells(order[at]!.server!, row.local!.cells) ? order[at] : undefined
        at++
      }

      if (same) {
        same.local = row.local
        previous = same
        continue
      }

      order.splice(at, 0, row)
      placed.add(row)
    }

    previous = row
  }

  return order
}

function mergeRow({ base, local, server }: MergedRow, options: RowOptions): { text: string, cells: readonly string[] } | undefined {
  if (!local || !server) {
    const typed = (local ?? server)!
    return { text: writeRow(typed.cells, typed, options), cells: typed.cells }
  }

  const cells: string[] = []
  for (let column = 0; column < Math.max(local.cells.length, server.cells.length); column++) {
    const [first, second] = [local.cells[column] ?? "", server.cells[column] ?? ""]
    const cell = base ? mergePiece(base.cells[column] ?? "", first, second) : first
    if (cell === undefined) {
      return undefined
    }

    cells.push(cell)
  }

  // As typed on the side that has these cells already
  const typed = [local, server].find(row => sameCells(row, cells)) ?? (local.cells.length === cells.length ? local : server)
  return { text: writeRow(cells, typed, options), cells }
}

/**
 * Whether the marks in a merged table join their cells to the same ones as on the sides that they came from.
 * @param rows The versions of its rows, with the header.
 */
function keepsMerges(table: Table, rows: readonly MergedRow[], local: Table, server: Table): boolean {
  const merged = table.header ? [table.header, ...table.rows] : table.rows
  const versions = new Map(merged.map((row, index) => [row, rows[index]!]))
  return merged.every((row, index) => row.cells.every((cell, column) => {
    if (!isMark(cell)) {
      return true
    }

    const owner = table.mergeAt(row, column)
    return ([["local", local], ["server", server]] as const).every(([name, side]) => {
      const own = rows[index]![name]
      if (own?.cells[column] !== cell) {
        return true
      }

      const before = side.mergeAt(own, column)
      return owner === undefined || before === undefined ? owner === before : owner.column === before.column && versions.get(owner.row)![name] === before.row
    })
  }))
}

const pick = <T>(base: T, local: T, server: T) => local === base ? server : local

/**
 * Merges a table, from its opening tag's line to its closing tag's.
 * @returns Undefined when both sides changed the same cell differently, or when one of them changed the columns.
 */
function mergeTable(base: Table, local: Table, server: Table): string | undefined {
  if (local.text === server.text || server.text === base.text) {
    return local.text
  }
  if (local.text === base.text) {
    return server.text
  }
  if ([local, server].some(side => (side.header === undefined) !== (base.header === undefined)) || hasOtherColumns(base, local) || hasOtherColumns(base, server)) {
    return undefined
  }

  const [before, here, there] = [base.place.options, local.place.options, server.place.options]
  const tag = tableTag({
    look: pick(before.look, here.look, there.look),
    fit: pick(before.fit, here.fit, there.fit),
    wrap: pick(before.wrap, here.wrap, there.wrap),
    sortable: pick(before.sortable, here.sortable, there.sortable)
  })
  const open = [local, server].find(({ place }) => tableTag(place.options) === tag)?.open ?? tag

  const alignOf = ({ place }: Table, column: number): TableAlign => place.source.aligns[column] ?? "left"
  const aligns = Array.from({ length: base.columns }, (_, column) => pick(alignOf(base, column), alignOf(local, column), alignOf(server, column)))
  const headerColumn = pick(base.place.source.headerColumn, local.place.source.headerColumn, server.place.source.headerColumn)
  const lines: { text: string, line: boolean }[] = []
  const expected: string[] = []
  const versions: MergedRow[] = []
  if (base.header) {
    versions.push({ base: base.header, local: local.header, server: server.header })
    const header = mergeRow(versions[0]!, { isFirst: true, headerColumn, isWhole: true })
    if (!header) {
      return undefined
    }

    lines.push({ text: header.text, line: false })
    expected.push(header.cells.join("\n"))
  }

  const rows = orderRows(base.rows, local.rows, server.rows)
  if (!rows) {
    return undefined
  }

  for (const row of rows) {
    const merged = mergeRow(row, { isFirst: lines.length === 0, headerColumn, isWhole: true })
    if (!merged) {
      return undefined
    }

    const isAcross = row.base && row.local && row.server ? pick(row.base.line, row.local.line, row.server.line) : (row.local ?? row.server)!.line
    versions.push(row)
    lines.push({ text: merged.text, line: isAcross })
    expected.push(merged.cells.join("\n"))
  }

  // Read again, so a table is never written that means something else
  const text = joinTable(open, local.close, base.header !== undefined, tableRuler(aligns), lines)
  const [place] = findTables(text)
  const isWhole = place?.start === 0 && place.end === text.length && place.source.headerColumn === headerColumn
  const result = isWhole ? place.source.rows.map(row => row.cells.map(cell => text.slice(cell.start, cell.end)).join("\n")) : []
  return isWhole && result.join("\n\n") === expected.join("\n\n") && keepsMerges(toTable(text, place), versions, local, server) ? text : undefined
}
// #endregion

// #region Texts
/**
 * Whether the rows of the tables in a text that was merged by line still mean what they did on their side. That depends on other rows: the first one can turn the header column on, and
 * a merged cell belongs to a row above.
 */
export function keepsRows(merged: string, local: string, server: string): boolean {
  // Numbers for the lines: many rows can belong to a long one
  const numbers = new Map<string, number>()
  const numberOf = (line: string) => numbers.get(line) ?? numbers.set(line, numbers.size).size - 1
  const read = (text: string) => findTables(text).flatMap(({ source }) => {
    const mergeAt = mergeFinder(source.merges)
    const lines = source.rows.map(row => text.slice(row.start, row.end))
    return source.rows.map((row, index) => ({
      line: lines[index]!,
      cells: row.cells.map((cell, column) => {
        const merge = mergeAt(index, column)
        return `${text.slice(cell.start, cell.end)}\n${merge && isCovered(merge, index, column) ? `${numberOf(lines[merge.row]!)} ${merge.column}` : ""}`
      }).join("\n")
    }))
  })
  const rows = read(merged)
  if (rows.length === 0) {
    return true
  }

  const known = new Map<string, Set<string>>()
  for (const { line, cells } of [...read(local), ...read(server)]) {
    known.set(line, (known.get(line) ?? new Set()).add(cells))
  }

  // A line that was in no table can be a row of one now, when the other side put the tags around it
  return rows.every(({ line, cells }) => known.get(line)?.has(cells) ?? true)
}

/**
 * A line of the text, or a whole table.
 */
interface Block {
  // The same in all versions of a line or a table, whatever its tick boxes and cells are
  key: string
  text: string
  table?: Table
}

function toBlocks(text: string, tables: readonly Table[], keyOf: (table: number) => string): Block[] {
  const lines = (part: string): Block[] => part.split("\n").map(line => ({ key: untick(line), text: line }))
  const blocks: Block[] = []
  let position = 0
  for (const [index, table] of tables.entries()) {
    const { start, end } = table.place
    if (start > position) {
      blocks.push(...lines(text.slice(position, start - 1)))
    }

    blocks.push({ key: keyOf(index), text: table.text, table })
    // After the line break that follows it
    position = end + 1
  }

  return position > text.length ? blocks : [...blocks, ...lines(text.slice(position))]
}

/**
 * Which table of the base each table of another version is: in their order when there are as many, otherwise those that have the most rows in common.
 */
function matchTables(base: readonly Table[], side: readonly Table[]): (number | undefined)[] {
  if (base.length === side.length) {
    return base.map((_, index) => index)
  }

  const rowsOf = (table: Table) => new Set([table.header, ...table.rows].map(row => row?.key))
  const [first, second] = [base.map(table => rowsOf(table)), side.map(table => rowsOf(table))]
  const places: (number | undefined)[] = Array.from({ length: side.length })
  for (const [a, b] of pairInOrder(base.length, side.length, (a, b) => [...first[a]!].filter(key => second[b]!.has(key)).length) ?? []) {
    places[b] = a
  }

  return places
}

/**
 * Merges two versions of a text whose lines can't be merged.
 * @returns Undefined when both sides changed the same thing differently.
 */
export function mergeTicksAndTables(base: string, local: string, server: string): string | undefined {
  const [baseTables, localTables, serverTables] = [base, local, server].map(text => findTables(text).map(place => toTable(text, place))) as [Table[], Table[], Table[]]
  // No line can have such a key, because it holds a line break
  const known = (index: number) => `table\n${index}`
  const blocksOf = (text: string, tables: Table[]) => {
    const places = matchTables(baseTables, tables)
    return toBlocks(text, tables, index => places[index] === undefined ? `new\n${untick(tables[index]!.text)}` : known(places[index]))
  }
  const before = toBlocks(base, baseTables, known)
  const here = blocksOf(local, localTables)
  const there = blocksOf(server, serverTables)

  const result: string[] = []
  // Adds blocks that are the same in the versions, apart from their boxes and cells; false when they can't be merged
  function add(first: readonly Block[], second: readonly Block[], third: readonly Block[]): boolean {
    for (const [index, block] of first.entries()) {
      const [other, another] = [second[index]!, third[index]!]
      const merged = block.table && other.table && another.table ? mergeTable(block.table, other.table, another.table) : mergePiece(block.text, other.text, another.text)
      if (merged === undefined) {
        return false
      }

      result.push(merged)
    }

    return true
  }

  // What only one side changed: `unchanged` are the other side's blocks in the place of `first`
  function change(first: readonly Block[], changed: readonly Block[], unchanged: readonly Block[]): boolean {
    if (first.length === changed.length) {
      return add(first, changed, unchanged)
    }

    // A box or a cell that the other side changed in a line that isn't there any more, or that can't be found
    if (first.some((block, index) => block.text !== unchanged[index]!.text)) {
      return false
    }

    result.push(...changed.map(block => block.text))
    return true
  }

  const keysOf = (blocks: readonly Block[]) => blocks.map(block => block.key)
  const localHunks = findHunks(keysOf(before), keysOf(here))
  const serverHunks = findHunks(keysOf(before), keysOf(there))
  let position = 0
  let localOffset = 0
  let serverOffset = 0
  while (localHunks.length > 0 || serverHunks.length > 0) {
    // The hunks of both sides that overlap or touch each other are one change
    const start = Math.min(localHunks[0]?.start ?? Infinity, serverHunks[0]?.start ?? Infinity)
    let end = start
    const taken: { local: Hunk[], server: Hunk[] } = { local: [], server: [] }
    for (;;) {
      const [list, into] = localHunks[0] && localHunks[0].start <= end ? [localHunks, taken.local] : [serverHunks, taken.server]
      if (!list[0] || list[0].start > end) {
        break
      }

      end = Math.max(end, list[0].start + list[0].length)
      into.push(list.shift()!)
    }

    if (!add(before.slice(position, start), here.slice(position + localOffset, start + localOffset), there.slice(position + serverOffset, start + serverOffset))) {
      return undefined
    }

    const growth = (hunks: readonly Hunk[]) => hunks.reduce((sum, hunk) => sum + hunk.otherLength - hunk.length, 0)
    const first = before.slice(start, end)
    const localPart = here.slice(start + localOffset, end + localOffset + growth(taken.local))
    const serverPart = there.slice(start + serverOffset, end + serverOffset + growth(taken.server))
    localOffset += growth(taken.local)
    serverOffset += growth(taken.server)
    position = end

    let isMerged: boolean
    if (taken.server.length === 0) {
      isMerged = change(first, localPart, serverPart)
    } else if (taken.local.length === 0) {
      isMerged = change(first, serverPart, localPart)
    } else {
      // The same change on both sides
      isMerged = localPart.length === serverPart.length && localPart.every((block, index) => block.text === serverPart[index]!.text)
      result.push(...localPart.map(block => block.text))
    }

    if (!isMerged) {
      return undefined
    }
  }

  return add(before.slice(position), here.slice(position + localOffset), there.slice(position + serverOffset)) ? result.join("\n") : undefined
}
// #endregion
