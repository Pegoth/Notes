import { trimSpaces } from "@/utils/calc.ts"
import { insertLine } from "@/utils/formatEdit.ts"
import { isBlank } from "@/utils/linkHost.ts"
import { DEFAULT_TABLE_OPTIONS, joinTable, MAX_TABLE_COLUMNS, readNumber, readTypedRow, type TableAlign, type TableOptions, tableRuler, tableTag, type TypedRow, writeRow } from "@/utils/tableFormat.ts"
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
  // As someone types them: a pipe has no backslash. Cells after the last one are empty.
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

  const separator = lines.some(line => line.includes("\t")) ? "\t" : (lines.every(line => line.includes(";")) ? ";" : undefined)
  const rows = (separator ? splitQuoted(text.replaceAll(/\r\n?/g, "\n"), separator) : lines.map(line => [line.trim()]))
    .filter(cells => cells.some(cell => cell !== ""))
    .map((cells): EditRow => ({ line: false, cells }))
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

/**
 * Puts an empty row above the row at `index`, or at the end. A line across stays above the row that has it.
 */
export function insertRow(table: EditTable, index: number): EditTable {
  return tidy({ ...table, rows: table.rows.toSpliced(index, 0, emptyRow(columnCount(table))) })
}

/**
 * Deletes a row. The line across above it stays, unless it was the last row. Without its header the table has none.
 */
export function deleteRow(table: EditTable, row: number): EditTable {
  const rows = table.rows.toSpliced(row, 1)
  if (table.rows[row]?.line && rows[row]) {
    rows[row] = { ...rows[row], line: true }
  }

  return tidy({ ...table, header: table.header && row > 0, rows: rows.length > 0 ? rows : [emptyRow(columnCount(table))] })
}

/**
 * Swaps a row with the one above or below it. The lines across stay where they are.
 */
export function moveRow(table: EditTable, row: number, by: 1 | -1): EditTable {
  const [from, to] = [table.rows[row]!, table.rows[row + by]!]
  return { ...table, rows: table.rows.with(row, { ...to, line: from.line }).with(row + by, { ...from, line: to.line }) }
}

export function insertColumn(table: EditTable, index: number): EditTable {
  const count = columnCount(table)
  return changeColumns(table, column => column < index ? column : column + 1, cells => padded(cells, count).toSpliced(index, 0, ""), aligns => aligns.toSpliced(index, 0, "left"))
}

/**
 * Deletes a column. Without its header column the table has none.
 */
export function deleteColumn(table: EditTable, index: number): EditTable {
  const count = columnCount(table)
  return changeColumns({ ...table, headerColumn: table.headerColumn && index > 0 }, column => column === index ? undefined : (column < index ? column : column - 1), cells => padded(cells, count).toSpliced(index, 1), aligns => aligns.toSpliced(index, 1))
}

export function moveColumn(table: EditTable, index: number, by: 1 | -1): EditTable {
  const count = columnCount(table)
  const swap = <T>(list: readonly T[]) => list.with(index, list[index + by]!).with(index + by, list[index]!)
  return changeColumns(table, column => column === index ? index + by : (column === index + by ? index : column), cells => swap(padded(cells, count)), aligns => swap(aligns))
}

/**
 * Changes the columns of every row, and with them the calculations that use a column by its number.
 * @param moved Where a column is afterwards; undefined for one that is gone.
 */
function changeColumns(table: EditTable, moved: (column: number) => number | undefined, change: (cells: readonly string[]) => string[], changeAligns: (aligns: readonly TableAlign[]) => TableAlign[]): EditTable {
  const names = new Set(headerNames(table))
  const rename = (name: string) => {
    // A header can be a number too, and comes first
    const column = /^\d{1,2}$/.test(name) && !names.has(name) ? Number(name) - 1 : -1
    const place = column < 0 ? undefined : moved(column)
    return place === undefined ? name : String(place + 1)
  }
  return tidy({ ...table, aligns: changeAligns(alignsOf(table)), rows: table.rows.map(row => ({ ...row, cells: change(row.cells.map(cell => renameReferences(cell, rename))) })) })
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

export function toggleHeader(table: EditTable): EditTable {
  return tidy({ ...table, header: !table.header })
}

/**
 * Whether the first column can be a header: not the only one.
 */
export const canHaveHeaderColumn = (table: EditTable) => columnCount(table) > 1

export function toggleHeaderColumn(table: EditTable): EditTable {
  return tidy({ ...table, headerColumn: !table.headerColumn })
}

/**
 * Whether a line across can be above the row.
 */
export const canHaveLine = (table: EditTable, row: number) => row > (table.header ? 1 : 0)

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
 * Puts the cells of a copied table into the cells from this one on. An empty table becomes the copied one and keeps its options.
 */
export function pasteTable(table: EditTable, row: number, column: number, pasted: EditTable): EditTable {
  if (table.rows.every(current => isEmptyRow(current))) {
    return { ...pasted, options: table.options, typed: table.typed }
  }

  const rows = [...table.rows]
  for (const [index, { cells }] of pasted.rows.entries()) {
    const target = rows[row + index] ?? emptyRow(1)
    const next = padded(target.cells, column + cells.length)
    next.splice(column, cells.length, ...cells)
    rows[row + index] = { ...target, cells: next.slice(0, MAX_TABLE_COLUMNS) }
  }

  return { ...table, rows }
}
// #endregion
