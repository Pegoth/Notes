import { trimSpaces } from "@/utils/calc.ts"
import { insertLine } from "@/utils/formatEdit.ts"
import { isBlank } from "@/utils/linkHost.ts"
import { DEFAULT_TABLE_OPTIONS, findMerges, isCovered, isMark, joinedRows, joinTable, MAX_TABLE_COLUMNS, mergeFinder, readNumber, readTypedRow, type TableAlign, type TableMerge, type TableOptions, tableRuler, tableTag, type TypedRow, writeRow } from "@/utils/tableFormat.ts"
import { findFormatPairs, findPipeText, findTables } from "@/utils/textFormat.ts"

/**
 * A table as the grids edit it (TableGrid). Every function gives a new one and leaves the old one as it is.
 */
export interface EditTable {
  options: TableOptions
  // The first row is the header
  header: boolean
  // The first column is a header
  headerColumn: boolean
  aligns: readonly TableAlign[]
  rows: readonly EditRow[]
  // Its tags and the line that aligns the columns as typed, with what they stand for
  typed?: { open: string, close: string, tag: string, ruler?: string, sides: string }
}

export interface EditRow {
  // A line across above it
  line: boolean
  // A pipe has no backslash. Cells after the last one are empty. < and ^ are the marks of merged cells, with a backslash they are characters.
  cells: readonly string[]
  typed?: TypedRow
}

// #region Cells
/**
 * A cell's text without the backslashes of its pipes.
 */
export function unescapeCell(cell: string): string {
  return replacePipes(cell, /\\\|/g, "|")
}

/**
 * The cell with a backslash before the pipes that would end it.
 */
export function escapePipes(cell: string): string {
  return replacePipes(cell, /\|/g, String.raw`\|`)
}

/**
 * The cell as it is written in the note: on one line, without spaces around it, and with its backslashes.
 */
export function escapeCell(cell: string): string {
  return escapePipes(trimSpaces(cell.replaceAll(/[\r\n]+/g, " ")))
}

/**
 * What someone sees who edits the cell: no backslash before a character that would be a mark.
 */
export const shownCell = (cell: string) => cell[0] === "\\" && isMark(cell.slice(1)) ? cell.slice(1) : cell

/**
 * The cell for what someone typed: merging has buttons, so a < is a character, also as the first one of "< 5".
 */
export const typedCell = (text: string) => isMark(trimSpaces(text)) ? `\\${trimSpaces(text)}` : text

// Leaves out where a pipe is only a character
function replacePipes(cell: string, pattern: RegExp, replacement: string): string {
  if (!cell.includes("|")) {
    return cell
  }

  let result = ""
  let position = 0
  for (const { start, end } of findPipeText(cell)) {
    if (start >= position) {
      result += cell.slice(position, start).replaceAll(pattern, () => replacement) + cell.slice(start, end)
      position = end
    }
  }

  return result + cell.slice(position).replaceAll(pattern, () => replacement)
}

// With a closing tag for code that has none: it would go on into the next cells, or make the table text
function closeCode(cell: string): string {
  const closed = `${cell}\${/code}`
  const count = (text: string) => findFormatPairs(text).filter(pair => pair.command === "code").length
  return cell.includes("${") && count(closed) > count(cell) ? closed : cell
}
// #endregion

// #region Reading and writing
/**
 * The table that is the whole text, from its opening tag's line to its closing one's; undefined when the text is something else.
 */
export function readTableText(text: string): EditTable | undefined {
  const [place] = findTables(text)
  if (!place || place.start !== 0 || place.end !== text.length) {
    return undefined
  }

  const { options, source } = place
  return {
    options,
    header: source.header,
    headerColumn: source.headerColumn,
    aligns: source.aligns,
    rows: source.rows.map(row => {
      const typed = readTypedRow(text, row)
      return { line: row.line, cells: typed.cells.map(cell => unescapeCell(cell)), typed }
    }),
    typed: {
      open: text.slice(0, text.indexOf("\n")),
      close: text.slice(text.lastIndexOf("\n") + 1),
      tag: tableTag(options),
      ruler: source.ruler && text.slice(source.ruler.start, source.ruler.end),
      sides: sidesOf(source)
    }
  }
}

/**
 * The table's text, from tag to tag. Rows and cells that didn't change stay as they were typed.
 */
export function writeTableText(table: EditTable): string {
  const text = write(table)
  if (isSameTable(table, readTableText(text))) {
    return text
  }

  return write({ ...table, rows: table.rows.map(row => ({ ...row, cells: row.cells.map(cell => closeCode(cell)) })) })
}

// The header and the sides of the columns, to compare
function sidesOf({ header, aligns }: Pick<EditTable, "header" | "aligns">): string {
  return [header ? "header" : "", ...aligns.slice(0, aligns.findLastIndex(align => align !== "left") + 1)].join("|")
}

function write(table: EditTable): string {
  const tag = tableTag(table.options)
  const columns = columnCount(table)
  const rows = table.rows.map(({ cells, line, typed }, index) => ({
    // The first row says how many columns there are, even when it is empty
    text: writeRow(padded(cells, index === 0 ? columns : 1).map(cell => escapeCell(cell)), typed, { isFirst: index === 0, headerColumn: table.headerColumn, isWhole: index === 0 }),
    line
  }))
  const ruler = table.typed?.sides === sidesOf(table) ? table.typed.ruler : tableRuler(table.aligns)
  return joinTable(table.typed?.tag === tag ? table.typed.open : tag, table.typed?.close ?? "${/table}", table.header, ruler, rows)
}

function isSameTable(table: EditTable, read: EditTable | undefined): boolean {
  const first = table.header ? 1 : 0
  return read !== undefined && read.header === table.header && read.headerColumn === (table.headerColumn && columnCount(table) > 1) && read.rows.length === table.rows.length && table.rows.every(({ cells, line }, index) => {
    const row = read.rows[index]!
    return row.line === (line && index > first) && Array.from({ length: Math.max(cells.length, row.cells.length) }, (_, column) => escapeCell(cells[column] ?? "") === escapeCell(row.cells[column] ?? "")).every(Boolean)
  })
}
// #endregion

// #region New tables
/**
 * An empty table with a header.
 */
export function emptyTable(columns = 3, rows = 3): EditTable {
  return { options: DEFAULT_TABLE_OPTIONS, header: true, headerColumn: false, aligns: [], rows: Array.from({ length: rows }, () => emptyRow(columns)) }
}

const emptyRow = (columns: number): EditRow => ({ line: false, cells: Array.from({ length: columns }, () => "") })

/**
 * A table from lines whose columns are parted by tabs (as copied from a spreadsheet or a web page), by pipes (as in Markdown), or by a semicolon in every line. Other lines
 * become a table with one column.
 * @returns undefined when there is nothing in the text, or too many columns.
 */
export function tableFromText(text: string): EditTable | undefined {
  const lines = text.replaceAll(/\r\n?/g, "\n").split("\n").filter(line => line.trim() !== "")
  if (lines.length === 0) {
    return undefined
  }

  const isTagged = lines.length > 2 && findTables(lines.join("\n")).length > 0
  const source = isTagged ? lines.slice(lines.findIndex(line => /^\s*\$\{table/i.test(line))) : lines
  if (isTagged || (!lines.some(line => line.includes("\t")) && lines.some(line => line.replaceAll(String.raw`\|`, "").includes("|")))) {
    // Markdown's line below the header can have fewer hyphens
    const isShortRuler = !isTagged && /^[-:|\s]+$/.test(lines[1] ?? "") && lines[1]!.includes("-")
    const joined = (isTagged ? source : ["${table}", ...isShortRuler ? lines.with(1, lines[1]!.replaceAll(/-+/g, "---")) : lines, "${/table}"]).join("\n")
    const [place] = findTables(joined)
    const table = place && readTableText(joined.slice(place.start, place.end))
    return table && { ...table, header: table.header || (!isTagged && !place.source.ruler && looksLikeHeader(table.rows)), rows: table.rows.map(({ line, cells }) => ({ line, cells })), typed: undefined }
  }

  // In these a < is a character
  const separator = lines.some(line => line.includes("\t")) ? "\t" : (lines.every(line => line.includes(";")) ? ";" : undefined)
  const rows = (separator ? splitQuoted(text.replaceAll(/\r\n?/g, "\n"), separator) : lines.map(line => [line.trim()]))
    .filter(cells => cells.some(cell => cell !== ""))
    .map((cells): EditRow => ({ line: false, cells: cells.map(cell => typedCell(cell)) }))
  return rows.length === 0 || rows.some(row => row.cells.length > MAX_TABLE_COLUMNS) ? undefined : { options: DEFAULT_TABLE_OPTIONS, header: looksLikeHeader(rows), headerColumn: false, aligns: [], rows }
}

/**
 * What the Table button works on: the table at the caret, or else the lines of the selection, which become a new one. Without a selection it is an empty one after the caret.
 * @returns undefined where a table would be text: in code, or in a slider's or a calculation's tags.
 */
export function findTableTarget(text: string, start: number, end: number): { start: number, end: number, existing: boolean, text: string } | undefined {
  const place = findTables(text).find(table => table.start <= start && end <= table.end)
  if (place) {
    return { start: place.start, end: place.end, existing: true, text: text.slice(place.start, place.end) }
  }

  if (isBlank(text.slice(start, end))) {
    start = end
  } else {
    start = start === 0 ? 0 : text.lastIndexOf("\n", start - 1) + 1
    // A selection that ends at the start of a line leaves that line alone
    const next = text.indexOf("\n", text[end - 1] === "\n" ? end - 1 : end)
    end = next === -1 ? text.length : next
  }

  return insertLine(text, start, end, "") && { start, end, existing: false, text: writeTableText(tableFromText(text.slice(start, end)) ?? emptyTable()) }
}

/**
 * Where the first cell of the first table in the text starts, for the caret; the end of the text without a table.
 */
export function firstCellStart(text: string): number {
  return findTables(text)[0]?.source.rows[0]?.cells[0]?.start ?? text.length
}

// The cells of a spreadsheet's lines: one with a separator, a quote or a line break in it is in quotes, which are doubled inside
function splitQuoted(text: string, separator: string): string[][] {
  const rows: string[][] = [[]]
  for (let position = 0; position <= text.length;) {
    let cell: string
    const quoted = text[position] === "\"" ? /^"((?:[^"]|"")*)"(?=[\t;\n]|$)/.exec(text.slice(position)) : null
    if (quoted) {
      cell = quoted[1]!.replaceAll("\"\"", "\"")
      position += quoted[0].length
    } else {
      const start = position
      while (position < text.length && text[position] !== separator && text[position] !== "\n") {
        position++
      }

      cell = text.slice(start, position)
    }

    rows.at(-1)!.push(cell.replaceAll(/\s*\n\s*/g, " ").trim())
    if (text[position] === "\n") {
      rows.push([])
    }

    position++
  }

  return rows
}

// Names above rows with numbers
function looksLikeHeader(rows: readonly EditRow[]): boolean {
  const hasNumber = (row: EditRow) => row.cells.some(cell => readNumber(cell) !== undefined)
  return rows.length > 1 && rows[0]!.cells.length > 1 && rows[0]!.cells.every(cell => cell !== "") && !hasNumber(rows[0]!) && rows.slice(1).some(row => hasNumber(row))
}
// #endregion

// #region Changes
export function columnCount(table: Pick<EditTable, "rows">): number {
  return table.rows.reduce((most, row) => Math.max(most, row.cells.length), 1)
}

export const isEmptyRow = (row: EditRow) => row.cells.every(cell => cell === "")

const padded = (cells: readonly string[], length: number) => Array.from({ length: Math.max(length, cells.length) }, (_, index) => cells[index] ?? "")
const alignsOf = (table: EditTable) => Array.from({ length: columnCount(table) }, (_, column) => table.aligns[column] ?? "left")

// The first row, and the first one below a header, have no line across above them. A single column is no header.
function tidy(table: EditTable): EditTable {
  const first = table.header ? 1 : 0
  if (table.headerColumn && columnCount(table) === 1) {
    table = { ...table, headerColumn: false }
  }

  return table.rows.some((row, index) => row.line && index <= first) ? { ...table, rows: table.rows.map((row, index) => row.line && index <= first ? { ...row, line: false } : row) } : table
}

function withRow(table: EditTable, row: number, change: (row: EditRow) => EditRow): EditTable {
  return { ...table, rows: table.rows.map((current, index) => index === row ? change(current) : current) }
}

export function setCell(table: EditTable, row: number, column: number, text: string): EditTable {
  return withRow(table, row, current => ({ ...current, cells: padded(current.cells, column + 1).with(column, text) }))
}

// #region Merged cells
/**
 * The merged cells of the table.
 */
export const mergesOf = (table: EditTable) => findMerges(table.rows, table.header)

// The table with empty cells in the place of the marks, and its merged cells: rows and columns change in this form, and closeMerges writes the marks again
function openMerges(table: EditTable): { table: EditTable, merges: TableMerge[] } {
  const merges = mergesOf(table)
  const mergeAt = mergeFinder(merges)
  const rows = merges.length === 0
    ? table.rows
    : table.rows.map((row, index) => row.cells.some((_, column) => isCovered(mergeAt(index, column), index, column)) ? { ...row, cells: row.cells.map((cell, column) => isCovered(mergeAt(index, column), index, column) ? "" : cell) } : row)
  return { table: { ...table, rows }, merges }
}

// Merged cells end at the end of the header and at a line across
function closeMerges(table: EditTable, merges: readonly TableMerge[]): EditTable {
  const kept: TableMerge[] = []
  const cells = table.rows.map(row => row.cells)
  for (const merge of merges) {
    let rows = 1
    while (rows < merge.rows && !table.rows[merge.row + rows]!.line && !(table.header && merge.row === 0)) {
      rows++
    }

    if (rows * merge.columns > 1) {
      kept.push({ ...merge, rows })
    }
    for (let row = merge.row; row < merge.row + rows; row++) {
      const { typed } = table.rows[row]!
      const next = padded(cells[row]!, merge.column + merge.columns)
      for (let column = merge.column; column < merge.column + merge.columns; column++) {
        if (isCovered(merge, row, column)) {
          next[column] = column === merge.column ? "^" : "<"
          // Either mark is right inside, so the one that was typed stays
          const mark = typed?.cells.length === next.length ? typed.cells[column] : undefined
          if (row > merge.row && column > merge.column && isMark(mark)) {
            next[column] = mark
          }
        }
      }

      cells[row] = next
    }
  }

  const result = { ...table, rows: table.rows.map((row, index) => row.cells === cells[index] ? row : { ...row, cells: cells[index]! }) }
  const nameOf = (merges: readonly TableMerge[]) => merges.map(({ row, column, rows, columns }) => [row, column, rows, columns].join(" ")).toSorted().join("|")
  if (nameOf(mergesOf(result)) === nameOf(kept)) {
    return result
  }

  // A mark that was only text would merge its cell where it is now
  const mergeAt = mergeFinder(kept)
  return { ...result, rows: result.rows.map((row, index) => ({ ...row, cells: row.cells.map((cell, column) => isCovered(mergeAt(index, column), index, column) ? cell : typedCell(cell)) })) }
}

// Where the rows, or the columns, from `start` on are when one was put in at `index`: inside a merged cell it makes that larger
const insertedAt = (index: number, start: number, length: number) => index <= start ? [start + 1, length] as const : [start, index < start + length ? length + 1 : length] as const
const deletedAt = (index: number, start: number, length: number) => index < start ? [start - 1, length] as const : [start, index < start + length ? length - 1 : length] as const

function changeRows(merges: readonly TableMerge[], change: (start: number, length: number) => readonly [number, number]): TableMerge[] {
  return merges.map(merge => {
    const [row, rows] = change(merge.row, merge.rows)
    return { ...merge, row, rows }
  }).filter(merge => merge.rows > 0)
}

const flip = ({ row, column, rows, columns }: TableMerge): TableMerge => ({ row: column, column: row, rows: columns, columns: rows })
const changeMergedColumns = (merges: readonly TableMerge[], change: (start: number, length: number) => readonly [number, number]) => changeRows(merges.map(merge => flip(merge)), change).map(merge => flip(merge))

/**
 * What a cell would be merged with on its right or below: the area of both. Merged cells are never cut, so it can take several of them.
 * @returns Undefined when there is nothing, when it wouldn't be a rectangle, or when the end of the header or a line across is between them.
 */
export function mergeArea(table: EditTable, row: number, column: number, direction: "right" | "down"): TableMerge | undefined {
  const merges = mergesOf(table)
  const area = { ...mergeFinder(merges)(row, column) ?? { row, column, rows: 1, columns: 1 } }
  if (direction === "right") {
    area.columns++
  } else {
    area.rows++
  }

  const columns = columnCount(table)
  for (;;) {
    const [bottom, right] = [area.row + area.rows, area.column + area.columns]
    if (bottom > table.rows.length || right > columns || (area.rows > 1 && ((table.header && area.row === 0) || table.rows.slice(area.row + 1, bottom).some(row => row.line)))) {
      return undefined
    }

    const cut = merges.find(merge => merge.row < bottom && merge.column < right && merge.row + merge.rows > area.row && merge.column + merge.columns > area.column &&
      (merge.row < area.row || merge.column < area.column || merge.row + merge.rows > bottom || merge.column + merge.columns > right))
    if (!cut) {
      return area
    }

    if (direction === "right" ? cut.row < area.row || cut.row + cut.rows > bottom : cut.column < area.column || cut.column + cut.columns > right) {
      return undefined
    }

    area.columns = Math.max(area.columns, cut.column + cut.columns - area.column)
    area.rows = Math.max(area.rows, cut.row + cut.rows - area.row)
  }
}

/**
 * Merges the cells of an area (see mergeArea). The first one gets the texts of all.
 */
export function mergeCells(table: EditTable, area: TableMerge): EditTable {
  const { table: open, merges } = openMerges(table)
  const isInside = (row: number, column: number) => row >= area.row && row < area.row + area.rows && column >= area.column && column < area.column + area.columns
  const inside = open.rows.flatMap((row, index) => row.cells.filter((_, column) => isInside(index, column)).map(cell => shownCell(cell)))
  const text = typedCell(inside.filter(cell => cell !== "").join(" "))
  const rows = open.rows.map((row, index) => index < area.row || index >= area.row + area.rows
    ? row
    : { ...row, cells: padded(row.cells, area.column + 1).map((cell, column) => isInside(index, column) ? (index === area.row && column === area.column ? text : "") : cell) })
  const merged = closeMerges({ ...open, rows }, [...merges.filter(merge => !isInside(merge.row, merge.column)), area])
  if (!table.header || area.row > 0) {
    return merged
  }

  // Calculations go on finding the columns whose names are gone: by the new name, or by their number
  const names = headerNames(open)
  const rename = (name: string) => {
    const column = names.indexOf(foldName(name))
    return foldName(name) === "" || !isInside(0, column) ? name : (column === area.column && !/[[\]{}$]/.test(text) ? text : String(column + 1))
  }
  return { ...merged, rows: merged.rows.map(row => ({ ...row, cells: row.cells.map(cell => renameReferences(cell, rename)) })) }
}

/**
 * Splits a merged cell. Its text stays in the first one.
 */
export function splitCell(table: EditTable, { row, column }: Pick<TableMerge, "row" | "column">): EditTable {
  const { table: open, merges } = openMerges(table)
  return closeMerges(open, merges.filter(merge => merge.row !== row || merge.column !== column))
}

// The rows or columns before `count` in another order: the one at `index`, with those that merged cells join to it, changes places with its neighbours. Undefined when it can't: those before
// `first` stay where they are.
function swapped(joined: ReadonlySet<number>, index: number, by: 1 | -1, first: number, count: number): number[] | undefined {
  const blockAt = (index: number) => {
    let [start, end] = [index, index + 1]
    while (joined.has(start)) {
      start--
    }

    while (joined.has(end)) {
      end++
    }

    return { start, end }
  }
  const own = blockAt(index)
  const other = by === 1 ? own.end : own.start - 1
  if (own.start < first || other < first || other >= count || blockAt(other).start < first) {
    return undefined
  }

  const [before, after] = by === 1 ? [own, blockAt(other)] : [blockAt(other), own]
  const places = Array.from({ length: count }, (_, place) => place)
  return [...places.slice(0, before.start), ...places.slice(after.start, after.end), ...places.slice(before.start, before.end), ...places.slice(after.end)]
}

const rowOrder = (table: EditTable, row: number, by: 1 | -1) => swapped(joinedRows(mergesOf(table)), row, by, table.header ? 1 : 0, table.rows.length)
const columnOrder = (table: EditTable, column: number, by: 1 | -1) => swapped(joinedRows(mergesOf(table).map(merge => flip(merge))), column, by, table.headerColumn ? 1 : 0, columnCount(table))

/**
 * Where a row is after moveRow; undefined when it can't move.
 */
export const movedRow = (table: EditTable, row: number, by: 1 | -1) => rowOrder(table, row, by)?.indexOf(row)

/**
 * Where a column is after moveColumn; undefined when it can't move.
 */
export const movedColumn = (table: EditTable, column: number, by: 1 | -1) => columnOrder(table, column, by)?.indexOf(column)
// #endregion

/**
 * Puts an empty row above the row at `index`, or at the end. A line across stays above the row that has it, and a merged cell gets larger when the row is inside it.
 */
export function insertRow(table: EditTable, index: number): EditTable {
  const { table: open, merges } = openMerges(table)
  return closeMerges(tidy({ ...open, rows: open.rows.toSpliced(index, 0, emptyRow(columnCount(open))) }), changeRows(merges, (start, length) => insertedAt(index, start, length)))
}

/**
 * Deletes a row. The line across above it stays, unless it was the last row. Without its header the table has none. The text of a merged cell stays as long as it has other rows.
 */
export function deleteRow(table: EditTable, row: number): EditTable {
  const { table: open, merges } = openMerges(table)
  const kept = merges.filter(merge => merge.row === row && merge.rows > 1)
  const rows = open.rows.toSpliced(row, 1)
  if (rows[row]) {
    const cells = padded(rows[row].cells, Math.max(0, ...kept.map(merge => merge.column + 1)))
    for (const { column } of kept) {
      cells[column] = open.rows[row]!.cells[column] ?? ""
    }

    rows[row] = { ...rows[row], line: rows[row].line || open.rows[row]!.line, cells }
  }

  return closeMerges(tidy({ ...open, header: open.header && row > 0, rows: rows.length > 0 ? rows : [emptyRow(columnCount(open))] }), changeRows(merges, (start, length) => deletedAt(row, start, length)))
}

/**
 * Swaps a row with the one above or below it, each with the rows that merged cells join to it. The lines across stay between them.
 */
export function moveRow(table: EditTable, row: number, by: 1 | -1): EditTable {
  const order = rowOrder(table, row, by)
  if (!order) {
    return table
  }

  const { table: open, merges } = openMerges(table)
  const joined = joinedRows(merges)
  // Joined rows have no line, so the lines go to the others in their order
  const lines = open.rows.filter((_, index) => !joined.has(index)).map(({ line }) => line)
  const rows = order.map(index => ({ ...open.rows[index]!, line: !joined.has(index) && lines.shift()! }))
  return closeMerges({ ...open, rows }, changeRows(merges, (start, length) => [order.indexOf(start), length]))
}

export function insertColumn(table: EditTable, index: number): EditTable {
  const count = columnCount(table)
  return changeColumns(table, column => column < index ? column : column + 1, cells => padded(cells, count).toSpliced(index, 0, ""), aligns => aligns.toSpliced(index, 0, "left"),
    merges => changeMergedColumns(merges, (start, length) => insertedAt(index, start, length)))
}

/**
 * Deletes a column. Without its header column the table has none. The text of a merged cell stays as long as it has other columns.
 */
export function deleteColumn(table: EditTable, index: number): EditTable {
  const count = columnCount(table)
  return changeColumns({ ...table, headerColumn: table.headerColumn && index > 0 }, column => column === index ? undefined : (column < index ? column : column - 1), (cells, row, merges) => {
    const next = padded(cells, count)
    const isKept = merges.some(merge => merge.row === row && merge.column === index && merge.columns > 1)
    return next.toSpliced(index, isKept ? 2 : 1, ...isKept ? [next[index]!] : [])
  }, aligns => aligns.toSpliced(index, 1), merges => changeMergedColumns(merges, (start, length) => deletedAt(index, start, length)))
}

/**
 * Swaps a column with the one on its left or right, each with the columns that merged cells join to it.
 */
export function moveColumn(table: EditTable, index: number, by: 1 | -1): EditTable {
  const order = columnOrder(table, index, by)
  if (!order) {
    return table
  }

  const count = columnCount(table)
  const move = <T>(list: readonly T[]) => order.map(column => list[column]!)
  return changeColumns(table, column => order.indexOf(column), cells => move(padded(cells, count)), aligns => move(aligns), merges => changeMergedColumns(merges, (start, length) => [order.indexOf(start), length]))
}

/**
 * Changes the columns of every row, and with them the calculations that use a column by its number.
 * @param moved Where a column is afterwards; undefined for one that is gone.
 */
function changeColumns(
  table: EditTable,
  moved: (column: number) => number | undefined,
  change: (cells: readonly string[], row: number, merges: readonly TableMerge[]) => string[],
  changeAligns: (aligns: readonly TableAlign[]) => TableAlign[],
  changeMerges: (merges: readonly TableMerge[]) => TableMerge[]
): EditTable {
  const { table: open, merges } = openMerges(table)
  const names = new Set(headerNames(table))
  const rename = (name: string) => {
    // A header can be a number too, and comes first
    const column = /^\d{1,2}$/.test(name) && !names.has(name) ? Number(name) - 1 : -1
    const place = column < 0 ? undefined : moved(column)
    // A number that is no column stays
    return place === undefined || place < 0 ? name : String(place + 1)
  }
  const rows = open.rows.map((row, index) => ({ ...row, cells: change(row.cells.map(cell => renameReferences(cell, rename)), index, merges) }))
  return closeMerges(tidy({ ...open, aligns: changeAligns(alignsOf(table)), rows }), changeMerges(merges))
}

const foldName = (name: string) => name.trim().toLowerCase()
const headerNames = (table: EditTable) => table.header ? table.rows[0]!.cells.map(cell => foldName(cell)) : []

// The names in [ ] in the cell's calculations
function renameReferences(cell: string, rename: (name: string) => string): string {
  return cell.includes("[") ? cell.replaceAll(/\$\{calc[^{}\n]*\}/gi, tag => tag.replaceAll(/\[([^[\]]*)\]/g, (_, name: string) => `[${rename(name)}]`)) : cell
}

/**
 * Makes the calculations follow a header that got another name.
 * @param before Its name before; the table has the new one.
 */
export function renameColumn(table: EditTable, column: number, before: string): EditTable {
  const [from, to] = [foldName(before), table.rows[0]?.cells[column]?.trim() ?? ""]
  // Formats, and what can't be in the brackets, make no name. Another column can still have the old one.
  if (!table.header || from === "" || to === "" || from === foldName(to) || /[[\]{}$]/.test(from + to) || headerNames(table).includes(from)) {
    return table
  }

  const rename = (name: string) => foldName(name) === from ? to : name
  return { ...table, rows: table.rows.map(row => ({ ...row, cells: row.cells.map(cell => renameReferences(cell, rename)) })) }
}

export function setAlign(table: EditTable, column: number, align: TableAlign): EditTable {
  return { ...table, aligns: alignsOf(table).with(column, align) }
}

/**
 * Turns the header row on or off. A merged cell doesn't go on below it.
 */
export function toggleHeader(table: EditTable): EditTable {
  const { table: open, merges } = openMerges(table)
  return closeMerges(tidy({ ...open, header: !open.header }), merges)
}

/**
 * Whether the first column can be a header: not the only one.
 */
export const canHaveHeaderColumn = (table: EditTable) => columnCount(table) > 1

export function toggleHeaderColumn(table: EditTable): EditTable {
  return tidy({ ...table, headerColumn: !table.headerColumn })
}

/**
 * Whether a line across can be above the row: not below the header, and not through a merged cell.
 */
export const canHaveLine = (table: EditTable, row: number) => row > (table.header ? 1 : 0) && !joinedRows(mergesOf(table)).has(row)

export function toggleLine(table: EditTable, row: number): EditTable {
  return withRow(table, row, current => ({ ...current, line: !current.line }))
}

/**
 * Adds a last row below a line across.
 * @param isSummed Whether a column gets the sum of the numbers above. The first of the others gets the label.
 */
export function addTotals(table: EditTable, isSummed: readonly boolean[], label: string): EditTable {
  const labelled = isSummed.indexOf(false)
  const cells = Array.from({ length: columnCount(table) }, (_, column) => isSummed[column] ? "${calc:sum(above)}" : (column === labelled ? label : ""))
  return tidy({ ...table, rows: [...table.rows, { line: true, cells }] })
}

/**
 * Puts the cells of a copied table into the cells from this one on. An empty table becomes the copied one and keeps its options. Merged cells that are there are split.
 */
export function pasteTable(table: EditTable, row: number, column: number, pasted: EditTable): EditTable {
  if (table.rows.every(current => isEmptyRow(current))) {
    return { ...pasted, options: table.options, typed: table.typed }
  }

  const { table: open, merges } = openMerges(table)
  const { table: source, merges: added } = openMerges(pasted)
  const rows = [...open.rows]
  for (const [index, { cells }] of source.rows.entries()) {
    const target = rows[row + index] ?? emptyRow(1)
    const next = padded(target.cells, column + cells.length)
    next.splice(column, cells.length, ...cells.map(cell => typedCell(cell)))
    rows[row + index] = { ...target, cells: next.slice(0, MAX_TABLE_COLUMNS) }
  }

  const [bottom, right] = [row + source.rows.length, column + columnCount(source)]
  const isOutside = (merge: TableMerge) => merge.row >= bottom || merge.column >= right || merge.row + merge.rows <= row || merge.column + merge.columns <= column
  return closeMerges({ ...open, rows }, [
    ...merges.filter(merge => isOutside(merge)),
    ...added.map(merge => ({ ...merge, row: merge.row + row, column: merge.column + column })).filter(merge => merge.column + merge.columns <= MAX_TABLE_COLUMNS)
  ])
}
// #endregion
