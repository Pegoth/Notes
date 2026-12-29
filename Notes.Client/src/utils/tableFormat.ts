/**
 * The lines between `${table}` and `${/table}`: a line per row, with | between the cells and \| for a pipe in one. Pipes at both ends of a row are a frame around it.
 * A line of hyphens below the first row makes that row the header, and as the first line it says that there is none. Its colons align the columns (:---: center, ---: right).
 * Every other line of hyphens is a line across the table, above the row after it. Blank lines don't count.
 * Two pipes right after the first cell of the first row (a || b | c) make the first column a header too. The other rows may have them there as well; elsewhere they are an empty cell.
 * A cell that is only < is merged with the one on its left, and one that is only ^ with the one above (see findMerges). \< and \^ are the characters.
 * Notes.Droid/Formatting/TableFormat.cs is a port of this file: both are checked against textFormat.cases.json. White space is spelled out, because \s differs between the two.
 */

import type { FormatRun } from "@/utils/textFormat.ts"
import { type CalcRange, calculate, type CalcVariables, formatNumber, trimSpaces } from "@/utils/calc.ts"

export type TableLook = "grid" | "rows" | "stripes"
export type TableAlign = "left" | "center" | "right"

export interface TableOptions {
  look: TableLook
  // Only as wide as its cells; otherwise a table takes up the whole width
  fit: boolean
  // Long texts wrap; otherwise a table that is too wide scrolls
  wrap: boolean
  // A click on a header sorts the rows
  sortable: boolean
}

export interface TableRow {
  // A line across the table above the row
  line?: true
  cells: FormatRun[][]
}

/**
 * A merged cell: the one at `row` and `column`, with the cells that it covers to the right and below.
 */
export interface TableMerge {
  row: number
  column: number
  rows: number
  columns: number
}

/**
 * A table to draw. Rows may have fewer cells than the table has columns.
 */
export interface FormatTable extends TableOptions {
  // The first row is the header
  header: boolean
  // The first column is a header
  headerColumn?: true
  // Columns after the last one are on the left
  aligns: TableAlign[]
  rows: TableRow[]
  // The cells that they cover are empty
  merges?: readonly TableMerge[]
}

interface Range {
  start: number
  end: number
}

export interface TableRowSource extends Range {
  line: boolean
  // Without the spaces around them
  cells: Range[]
}

/**
 * Where the rows and the cells of a table are in its text.
 */
export interface TableSource {
  header: boolean
  headerColumn: boolean
  aligns: TableAlign[]
  // The line that says whether there is a header, and how the columns are aligned
  ruler?: Range
  rows: TableRowSource[]
  merges: TableMerge[]
}

export const TABLE_LOOKS: readonly TableLook[] = ["grid", "rows", "stripes"]
export const DEFAULT_TABLE_OPTIONS: Readonly<TableOptions> = { look: "grid", fit: false, wrap: false, sortable: false }

/**
 * The most columns a table can have. The text may be another user's: 100 000 pipes would be as many cells in one row.
 */
export const MAX_TABLE_COLUMNS = 50

// #region Reading
/**
 * The options of a table's opening tag, in any order; undefined when one is unknown, or says the opposite of another.
 * @param value What follows the tag's name; undefined when nothing does.
 */
export function readTableOptions(value: string | undefined): TableOptions | undefined {
  const options: Partial<TableOptions> = {}
  for (const part of value === undefined ? [] : value.split("/")) {
    const name = trimSpaces(part).toLowerCase()
    const look = TABLE_LOOKS.find(item => item === name)
    if (look && options.look === undefined) {
      options.look = look
    } else if ((name === "full" || name === "fit") && options.fit === undefined) {
      options.fit = name === "fit"
    } else if ((name === "scroll" || name === "wrap") && options.wrap === undefined) {
      options.wrap = name === "wrap"
    } else if (name === "sortable" && !options.sortable) {
      options.sortable = true
    } else {
      return undefined
    }
  }

  return { ...DEFAULT_TABLE_OPTIONS, ...options }
}

const isSpace = (char: string | undefined) => char !== undefined && " \t\u00A0".includes(char)

/**
 * The line around a tag that has it for itself, apart from spaces; undefined when there is something else on it.
 */
export function lineAround(text: string, tag: Range): Range | undefined {
  let { start, end } = tag
  while (start > 0 && isSpace(text[start - 1])) {
    start--
  }

  while (end < text.length && isSpace(text[end])) {
    end++
  }

  return (start === 0 || text[start - 1] === "\n") && (end === text.length || text[end] === "\n") ? { start, end } : undefined
}

/**
 * The cells of a line, without the spaces around them; undefined when there are far too many.
 * @param raw Where a pipe is text, in order: code and tags. Those before the line are passed over from `next` on.
 */
function readCells(text: string, line: Range, raw: readonly Range[], next = 0): Range[] | undefined {
  const cuts: number[] = []
  for (let position = line.start, skipped = next; position < line.end; position++) {
    while (skipped < raw.length && raw[skipped]!.end <= position) {
      skipped++
    }

    if (skipped < raw.length && raw[skipped]!.start <= position) {
      position = raw[skipped]!.end - 1
    } else if (text[position] === "\\" && text[position + 1] === "|") {
      position++
    } else if (text[position] === "|" && cuts.push(position) > MAX_TABLE_COLUMNS + 2) {
      return undefined
    }
  }

  const cells = [...cuts, line.end].map((end, index) => {
    let start = index === 0 ? line.start : cuts[index - 1]! + 1
    while (start < end && isSpace(text[start])) {
      start++
    }

    while (end > start && isSpace(text[end - 1])) {
      end--
    }

    return { start, end }
  })

  // The pipes at both ends are a frame only together, so "| 5" starts with an empty cell
  return cells.length > 2 && isEmpty(cells[0]!) && isEmpty(cells.at(-1)!) ? cells.slice(1, -1) : cells
}

const isEmpty = (cell: Range) => cell.start === cell.end

// Whether there are two pipes after the first cell, with a cell after them. They were read as an empty cell.
function hasHeaderLine(text: string, cells: readonly Range[]): boolean {
  return cells.length > 2 && isEmpty(cells[1]!) && text[cells[1]!.start - 1] === "|" && text[cells[1]!.start] === "|"
}

// The sides that a line of hyphens gives the columns; undefined when the line is something else
function readRuler(text: string, line: Range): TableAlign[] | undefined {
  if (!/^[-:| \t\u00A0]+$/.test(text.slice(line.start, line.end))) {
    return undefined
  }

  const cells = readCells(text, line, []) ?? []
  const parts = (hasHeaderLine(text, cells) ? cells.toSpliced(1, 1) : cells).map(cell => text.slice(cell.start, cell.end))
  if (parts.length === 0 || parts.length > MAX_TABLE_COLUMNS || !parts.every(part => /^:?-{3,}:?$/.test(part))) {
    return undefined
  }

  const aligns = parts.map((part): TableAlign => part.endsWith(":") ? (part.startsWith(":") ? "center" : "right") : "left")
  while (aligns.at(-1) === "left") {
    aligns.pop()
  }

  return aligns
}

/**
 * Reads the lines from `start` up to `end`, the start of the closing tag's line; undefined when they are no table: no row, or too many columns.
 * @param raw Where a pipe is text: the code and the tags in these lines, in order. None of them goes over a line break.
 */
export function readTable(text: string, start: number, end: number, raw: readonly Range[]): TableSource | undefined {
  const source: TableSource = { header: false, headerColumn: false, aligns: [], rows: [], merges: [] }
  let isAcross = false
  let hasMarks = false
  for (let lineStart = start, next = 0; lineStart < end;) {
    const lineEnd = text.indexOf("\n", lineStart)
    const line = { start: lineStart, end: lineEnd }
    lineStart = lineEnd + 1
    while (next < raw.length && raw[next]!.end <= line.start) {
      next++
    }

    const cells = readCells(text, line, raw, next)
    if (!cells) {
      return undefined
    }

    if (cells.length === 1 && isEmpty(cells[0]!) && !text.slice(line.start, line.end).includes("|")) {
      continue
    }

    const aligns = readRuler(text, line)
    if (!aligns) {
      const hasLine = hasHeaderLine(text, cells)
      source.headerColumn ||= hasLine && source.rows.length === 0
      if (hasLine && source.headerColumn) {
        cells.splice(1, 1)
      }

      if (cells.length > MAX_TABLE_COLUMNS) {
        return undefined
      }

      hasMarks ||= cells.some(cell => isMark(text.slice(cell.start, cell.end)))
      source.rows.push({ ...line, line: isAcross && source.rows.length > (source.header ? 1 : 0), cells })
      isAcross = false
    } else if (!source.ruler && source.rows.length <= 1) {
      source.header = source.rows.length === 1
      source.aligns = aligns
      source.ruler = line
    } else {
      isAcross = true
    }
  }

  if (hasMarks) {
    source.merges = findMerges(source.rows.map(row => ({ line: row.line, cells: row.cells.map(cell => text.slice(cell.start, cell.end)) })), source.header)
  }

  return source.rows.length === 0 ? undefined : source
}
// #endregion

// #region Merged cells
export type TableMark = "<" | "^"

/**
 * Whether the cell's text merges it with another one, where there is one.
 */
export const isMark = (cell: string | undefined): cell is TableMark => cell === "<" || cell === "^"

/**
 * The merged cells: a cell with < after it in its row, and rows below that have ^ under it and < or ^ under the rest. Neither the end of the header nor a line across is inside one.
 * A mark that belongs to none is text.
 */
export function findMerges(rows: readonly { line: boolean, cells: readonly string[] }[], header: boolean): TableMerge[] {
  const merges: TableMerge[] = []
  for (const [row, { cells }] of rows.entries()) {
    // An empty cell at the end of a row can be left out, and still be merged with the one below
    for (let column = 0; column < Math.max(cells.length, rows[row + 1]?.cells.length ?? 0); column++) {
      if (isMark(cells[column])) {
        continue
      }

      // Two merged cells never overlap: a mark right of a cell or below it can't belong to an earlier one without the cell itself
      const merge = { row, column, rows: 1, columns: 1 }
      while (cells[column + merge.columns] === "<") {
        merge.columns++
      }

      for (let next = rows[row + 1]; next && !next.line && !(header && row === 0); next = rows[row + merge.rows]) {
        const { cells } = next
        if (cells[column] !== "^" || !Array.from({ length: merge.columns }, (_, index) => cells[column + index]).every(cell => isMark(cell))) {
          break
        }

        merge.rows++
      }

      if (merge.rows * merge.columns > 1) {
        merges.push(merge)
      }
    }
  }

  return merges
}

/**
 * Finds the merged cell that a place in the table belongs to.
 */
export function mergeFinder(merges: readonly TableMerge[] = []): (row: number, column: number) => TableMerge | undefined {
  const places = new Map<number, TableMerge>()
  for (const merge of merges) {
    for (let row = merge.row; row < merge.row + merge.rows; row++) {
      for (let column = merge.column; column < merge.column + merge.columns; column++) {
        places.set(row * MAX_TABLE_COLUMNS + column, merge)
      }
    }
  }

  return (row, column) => places.get(row * MAX_TABLE_COLUMNS + column)
}

/**
 * Whether a place is covered by the merged cell that it belongs to.
 */
export const isCovered = (merge: TableMerge | undefined, row: number, column: number) => merge !== undefined && (merge.row !== row || merge.column !== column)

/**
 * The rows that a merged cell joins to the one above.
 */
export function joinedRows(merges: readonly TableMerge[] = []): Set<number> {
  return new Set(merges.flatMap(({ row, rows }) => Array.from({ length: rows - 1 }, (_, index) => row + index + 1)))
}
// #endregion

// #region Writing
/**
 * The opening tag for the options, without those that are the default.
 */
export function tableTag({ look, fit, wrap, sortable }: TableOptions): string {
  const names = [look === DEFAULT_TABLE_OPTIONS.look ? "" : look, fit ? "fit" : "", wrap ? "wrap" : "", sortable ? "sortable" : ""].filter(name => name !== "")
  return `\${table${names.length > 0 ? `:${names.join("/")}` : ""}}`
}

/**
 * The line of hyphens that aligns the columns; undefined when they are all on the left.
 */
export function tableRuler(aligns: readonly TableAlign[]): string | undefined {
  return aligns.some(align => align !== "left") ? aligns.map(align => ({ left: "---", center: ":---:", right: "---:" })[align]).join(" | ") : undefined
}

/**
 * A row as it was typed.
 */
export interface TypedRow {
  text: string
  // As in the text, with their backslashes
  cells: readonly string[]
  // Where they are in it
  places: readonly Range[]
}

export function readTypedRow(text: string, row: TableRowSource): TypedRow {
  return {
    text: text.slice(row.start, row.end),
    cells: row.cells.map(cell => text.slice(cell.start, cell.end)),
    places: row.cells.map(cell => ({ start: cell.start - row.start, end: cell.end - row.start }))
  }
}

const isRuler = (line: string) => readRuler(line, { start: 0, end: line.length }) !== undefined

export interface RowOptions {
  // The table's first row, whose pipes say whether there is a header column
  isFirst: boolean
  headerColumn: boolean
  // Writes empty cells at the end too. Otherwise they are left out, as a table is as wide as its longest row.
  isWhole?: boolean
}

/**
 * A line with these cells. As much as possible stays as it was typed, so the history and other devices' changes see only what is different.
 * @param cells As they are in the text: a pipe has its backslash.
 * @param typed The row they were in before.
 */
export function writeRow(cells: readonly string[], typed: TypedRow | undefined, { isFirst, headerColumn, isWhole }: RowOptions): string {
  const hasLine = isFirst && headerColumn && cells.length > 1
  const isFramed = cells.length > (hasLine ? 1 : 2) && cells[0] === "" && cells.at(-1) === ""
  if (typed && typed.cells.length === cells.length) {
    let { text } = typed
    for (let column = cells.length - 1; column >= 0; column--) {
      if (column === 0 && cells.length > 1) {
        text = writeHeaderLine(text, typed.places[0]!.end, typed.places[1]!.start, { isFirst, headerColumn })
      }

      const { start, end } = typed.places[column]!
      if (cells[column] !== typed.cells[column]) {
        // The place of an empty cell is right before the pipe, or at the end. It gets spaces around it when the others have them.
        const isSpaced = start === end && / \||\| /.test(typed.text)
        const before = isSpaced && text[start - 1] === "|" ? " " : ""
        const after = isSpaced && text[start] === "|" ? " " : ""
        text = text.slice(0, start) + before + cells[column]! + after + text.slice(end)
      }
    }

    if (text === typed.text || (!isFramed && isRow(text))) {
      return text
    }
  }

  let count = cells.length
  while (!isWhole && count > 1 && cells[count - 1] === "") {
    count--
  }

  const line = joinCells(cells.slice(0, count), hasLine)
  if (isRow(line)) {
    return line
  }

  // Only hyphens would be a line across. With an empty cell they aren't, and otherwise another hyphen has to do.
  const whole = joinCells(cells, hasLine)
  return isRow(whole) ? whole : joinCells(cells.map(cell => cell.replaceAll("-", "\u2010")), hasLine)
}

// The row with the right pipes between its first two cells, the places `start` to `end`: two in the first row for a header column, and never two by accident
function writeHeaderLine(text: string, start: number, end: number, { isFirst, headerColumn }: RowOptions): string {
  const typed = text.slice(start, end)
  let line = typed
  if (isFirst || !headerColumn) {
    line = typed.replace(/\|+/, headerColumn ? "||" : "|")
  }

  // An empty second cell gets a space, or its two pipes would be the header's line
  if ((isFirst || headerColumn) && line.endsWith("|") && !line.endsWith("||") && text[end] === "|") {
    line += " "
  }

  return text.slice(0, start) + line + text.slice(end)
}

// Whether the line is a row, and not the table's tag, a line across or nothing
function isRow(line: string): boolean {
  return trimSpaces(line) !== "" && !isRuler(line) && !/^\$\{\/?table[^{}]*\}$/i.test(trimSpaces(line))
}

function joinCells(cells: readonly string[], hasHeaderLine: boolean): string {
  // An empty cell is one space
  const [first, ...others] = cells.map(cell => cell === "" ? " " : ` ${cell} `)
  const line = hasHeaderLine ? `${first}||${others.join("|")}` : [first, ...others].join("|")
  const trimmed = trimSpaces(line)
  // Pipes at both ends would be read as a frame, so they get one
  return trimmed === "" || !isRow(trimmed) || (trimmed.startsWith("|") && trimmed.endsWith("|")) ? `|${line}|` : trimmed
}

/**
 * The lines of a table, from its opening tag to its closing one.
 * @param ruler The line that aligns the columns, when one is needed.
 * @param rows The header is the first one.
 */
export function joinTable(open: string, close: string, header: boolean, ruler: string | undefined, rows: readonly { text: string, line: boolean }[]): string {
  const lines = [open]
  // Without a header, a line of hyphens after the first row would make that row the header
  if (!header && (ruler !== undefined || rows[1]?.line)) {
    lines.push(ruler ?? "---")
  }

  for (const [index, { text, line }] of rows.entries()) {
    if (line && index > (header ? 1 : 0)) {
      lines.push("---")
    }

    lines.push(text)
    if (index === 0 && header) {
      lines.push(ruler ?? "---")
    }
  }

  return [...lines, close].join("\n")
}
// #endregion

// #region Sorting
export interface TableSort {
  column: number
  down: boolean
}

/**
 * A row in the order to show.
 */
export interface TableOrder {
  // Its place in the table's rows
  index: number
  line: boolean
  // A merged cell joins it to the row before
  joined: boolean
}

/**
 * What a cell shows, without its formats. Calculations are their plain results, whatever format they are shown in.
 */
export function cellText(cell: readonly FormatRun[], results: ReadonlyMap<FormatRun, number | undefined>): string {
  return cell.map(run => {
    if (run.calc === undefined) {
      return run.text
    }

    const result = results.get(run)
    return result === undefined ? run.fallback ?? "" : formatNumber(result, ".", 10)
  }).join("")
}

/**
 * The rows below the header, as typed or sorted by a column: numbers first, then texts, and empty cells at the end either way. The lines across stay where they are, and rows are
 * sorted only between two of them, so a line with the totals stays at the end. Rows that a merged cell joins stay together, in the place of the first one.
 */
export function orderRows(table: FormatTable, results?: ReadonlyMap<FormatRun, number | undefined>, sort?: TableSort, locale?: string): TableOrder[] {
  const joined = joinedRows(table.merges)
  const parts: { line: boolean, blocks: number[][] }[] = [{ line: false, blocks: [] }]
  for (let index = table.header ? 1 : 0; index < table.rows.length; index++) {
    if (table.rows[index]!.line) {
      parts.push({ line: true, blocks: [] })
    }

    const { blocks } = parts.at(-1)!
    if (joined.has(index)) {
      blocks.at(-1)!.push(index)
    } else {
      blocks.push([index])
    }
  }

  if (sort && results) {
    const collator = new Intl.Collator(locale, { numeric: true })
    const mergeAt = mergeFinder(table.merges)
    const keys = table.rows.map((_, index) => {
      const { row, column } = mergeAt(index, sort.column) ?? { row: index, column: sort.column }
      const text = cellText(table.rows[row]!.cells[column] ?? [], results)
      return { text, number: readNumber(text) }
    })
    const compare = ([a]: number[], [b]: number[]) => {
      const [first, second] = [keys[a!]!, keys[b!]!]
      if (first.text === "" || second.text === "") {
        return Number(first.text === "") - Number(second.text === "")
      }

      const difference = first.number !== undefined && second.number !== undefined
        ? first.number - second.number
        : Number(first.number === undefined) - Number(second.number === undefined) || collator.compare(first.text, second.text)
      return sort.down ? -difference : difference
    }

    for (const part of parts) {
      part.blocks.sort(compare)
    }
  }

  return parts.flatMap(({ line, blocks }) => blocks.flat().map((index, place) => ({ index, line: line && place === 0, joined: joined.has(index) })))
}
// #endregion

// #region Calculating
// The sign of a currency: spelled out, because the Unicode classes differ between JavaScript and .NET
const CURRENCY = String.raw`[$\u00A2-\u00A5\u0E3F\u20A0-\u20CF\uFF04\uFFE0\uFFE1\uFFE5\uFFE6]`
const SIGN = String.raw`[-+\u2212]?`
const SPACE = String.raw`[ \t\u00A0\u2009\u202F]`
// What a unit doesn't start with: a digit, a space or a punctuation mark. So "12.29." and "5-6" aren't numbers with a unit.
const UNIT_START = String.raw`[^\d \t\u00A0\u2009\u202F.,:;!?+*/=<>()[\]|\\_~^#&\u2010-\u2015\u2212-]`
const UNIT_PART = String.raw`[^\d \t\u00A0\u2009\u202F]`
// One word, with digits only in square and cubic measures: "2x5" isn't 2
const UNIT = `(?:${UNIT_START}${UNIT_PART}{0,9}|(?:${UNIT_START}${UNIT_PART}{0,6})?[kcdm]?m[23])`

// A number as people write it: a point or a comma before the decimals, spaces between thousands, a currency or a unit, and a sign on either side of the currency
const NUMBER = new RegExp(String.raw`^(?:(${SIGN})${CURRENCY}${SPACE}?)?(${SIGN})((?:\d{1,3}(?:${SPACE}\d{3})+|\d+)(?:[.,]\d+)?|[.,]\d+)${SPACE}*${UNIT}?$`)
const STARTS_AS_NUMBER = new RegExp(String.raw`^(?:${SIGN}${CURRENCY}${SPACE}?)?${SIGN}[.,]?\d`)
// Dates, times and ordinals ("29. december", "1.") are text
const DATE_OR_TIME = /^(?:\d{1,4}([-./]) ?\d{1,2}\1 ?\d{1,4}(?!\d)|\d{1,2}\. ?\d{1,2}\.(?!\d)|\d{1,2}:\d{2}(?!\d)|\d+\.(?: ?[^\d ]|$))/

/**
 * The number that a cell's text stands for; undefined when it isn't one.
 */
export function readNumber(text: string): number | undefined {
  const match = NUMBER.exec(text)
  if (!match || (match[1] && match[2])) {
    return undefined
  }

  const sign = match[1] || match[2]
  const value = Number(match[3]!.replaceAll(/[^\d.,]/g, "").replace(",", "."))
  // Adding zero turns -0 into 0
  return (sign === "" || sign === "+" ? value : -value) + 0
}

interface CellValue {
  text: string
  // A calculation in it failed
  failed: boolean
  number?: number
}

// Lower case one character at a time, as the C# port does it
function foldName(name: string): string {
  return name.replaceAll(/[A-Z\u0080-\uFFFF]/g, char => {
    const lower = char.toLowerCase()
    return lower.length === 1 ? lower : char
  })
}

/**
 * The results of the calculations in a table's cells, by their runs; undefined for one that fails.
 * - `[Price]` is the row's cell in the column with that header, and `[2]` the one in the second column. An empty cell is 0. A merged cell is the cell of all its places.
 * - `above` and `left` are the numbers above the cell, up to the next line across, or left of it, without the headers. A merged cell counts once, in its first row and column. Text is left out;
 *   something that looks like a number but can't be read as one fails.
 */
export function calculateTable(table: FormatTable, variables: CalcVariables): Map<FormatRun, number | undefined> {
  const results = new Map<FormatRun, number | undefined>()
  const columns = table.rows.reduce((most, row) => Math.max(most, row.cells.length), 0)
  const firstRow = table.header ? 1 : 0
  const mergeAt = mergeFinder(table.merges)

  // The first of two columns with the same name counts
  const names = new Map<string, number>()
  for (const [column, cell] of (table.header ? table.rows[0]!.cells : []).entries()) {
    const name = foldName(trimSpaces(cell.map(run => run.tick === undefined ? run.text : "").join("")))
    if (name !== "" && !names.has(name)) {
      names.set(name, column)
    }
  }

  // The numbers of each column from the last line across up to the row `next`, and whether one of the cells can't be read
  const columnsAbove: { next: number, numbers: number[], failed: boolean }[] = []

  // Null while a cell is being calculated: one that needs its own result fails
  const values = table.rows.map((): (CellValue | null | undefined)[] => [])

  function valueOf(row: number, column: number): CellValue | null {
    const known = values[row]![column]
    if (known !== undefined) {
      return known
    }

    values[row]![column] = null
    const ranges = new Map<CalcRange, readonly number[] | undefined>()
    const cells = {
      cell: (name: string) => numberOf(row, name),
      range: (range: CalcRange) => {
        if (!ranges.has(range)) {
          ranges.set(range, range === "above" ? numbersAbove(row, column) : numbersLeft(row, column))
        }

        return ranges.get(range)
      }
    }

    let text = ""
    let failed = false
    for (const run of table.rows[row]!.cells[column] ?? []) {
      if (run.calc === undefined) {
        text += run.tick === undefined ? run.text : ""
        continue
      }

      const result = calculate(run.calc, variables, cells)
      results.set(run, result)
      failed ||= result === undefined && run.fallback === undefined
      text += result === undefined ? run.fallback ?? "" : formatNumber(result, ".", 10)
    }

    text = trimSpaces(text)
    return values[row]![column] = { text, failed, number: failed ? undefined : readNumber(text) }
  }

  function numberOf(row: number, name: string): number | undefined {
    const column = names.get(foldName(name)) ?? (/^\d{1,2}$/.test(name) ? Number(name) - 1 : -1)
    if (column < 0 || column >= columns) {
      return undefined
    }

    const merge = mergeAt(row, column)
    const value = valueOf(merge?.row ?? row, merge?.column ?? column)
    return value && !value.failed && value.text === "" ? 0 : value?.number
  }

  // Adds the cell's number, if it has one; false when it should have one but can't be read
  function collect(numbers: number[], row: number, column: number): boolean {
    const value = valueOf(row, column)
    if (value?.number === undefined) {
      return value !== null && !value.failed && (!STARTS_AS_NUMBER.test(value.text) || DATE_OR_TIME.test(value.text))
    }

    numbers.push(value.number)
    return true
  }

  // The rows above are done, so each column is read once from the top: thousands of totals below each other would take seconds otherwise
  function numbersAbove(row: number, column: number): readonly number[] | undefined {
    const above = columnsAbove[column] ??= { next: firstRow, numbers: [], failed: false }
    for (; above.next < row; above.next++) {
      if (table.rows[above.next]!.line) {
        above.numbers = []
        above.failed = false
      }

      above.failed = !collect(above.numbers, above.next, column) || above.failed
    }

    return above.failed ? undefined : above.numbers
  }

  function numbersLeft(row: number, column: number): number[] | undefined {
    const numbers: number[] = []
    for (let index = table.headerColumn ? 1 : 0; index < column; index++) {
      if (!collect(numbers, row, index)) {
        return undefined
      }
    }

    return numbers
  }

  // From the top, so the cells above are done and nothing nests deeper than a row
  for (const [row, { cells }] of table.rows.entries()) {
    for (const [column, cell] of cells.entries()) {
      if (cell.some(run => run.calc !== undefined)) {
        valueOf(row, column)
      }
    }
  }

  return results
}
// #endregion
