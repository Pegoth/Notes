/**
 * Text formatting: `${name}` or `${name:value}` (also `${name=value}`) opens a format and `${/name}` closes it.
 * A closing tag closes the latest open tag of the same command; tags that don't pair up stay as text.
 * A line of three or more hyphens and nothing else is a separator.
 * Code is raw: `${code}` pairs with the next `${/code}`, and the tags and separators between them are text. With both tags alone on their lines it is a block.
 * A slider (`${slider:name/min/default/max[/step]}`) and a calculation (`${calc:expression}`) need no closing tag. A closing tag on the same line, with no other tag of
 * the command before it, ends the slider's label or the text shown when the calculation fails; the tags between are text, as in code.
 * A link (`${link:address}`) shows its text and opens its address. Its text may be formatted, but holds no slider, calculation, code block or other link. A plain address is a
 * link too, except in code and in a link's text. A link whose text names another site than its address (see linkHost.ts) loses its text.
 * `[ ]` and `[x]` are tick boxes, except in code, in an address and in a link's text. A backslash before one of the brackets shows them as text.
 * A table is the lines between `${table}` and `${/table}`, each alone on its line (see tableFormat.ts). Its cells hold formats, which may run over several of them, but no slider or
 * code block, and a link stays within its cell. It may have options, `${table:rows/fit/wrap/sortable}`.
 * Notes.Droid/Formatting/TextFormat.cs is a port of this file: both are checked against textFormat.cases.json.
 */

import { trimSpaces } from "@/utils/calc.ts"
import { findAddresses, findNamedSites, fitsHost, isBlank, mayHaveAddress, readAddressHost } from "@/utils/linkHost.ts"
import { type FormatTable, isCovered, isMark, lineAround, mergeFinder, readTable, readTableOptions, type TableOptions, type TableSource } from "@/utils/tableFormat.ts"

export type FormatCommand = "color" | "bold" | "italic" | "underline" | "size" | "power" | "subscript" | "code" | "link"
// The tags that stand for something rather than give text a look: a slider of a note's variable and a calculation with them
export type ValueCommand = "slider" | "calc"
export type FormatScript = "power" | "subscript"

// Each command's two spellings: the short one, which the editor's buttons write, and the full one
export const FORMAT_NAMES: Readonly<Record<FormatCommand, readonly [string, string]>> = {
  color: ["c", "color"],
  bold: ["b", "bold"],
  italic: ["i", "italic"],
  underline: ["u", "underline"],
  size: ["s", "size"],
  power: ["pow", "power"],
  subscript: ["sub", "subscript"],
  code: ["code", "code"],
  link: ["l", "link"]
}

export const VALUE_NAMES: Readonly<Record<ValueCommand, readonly [string, string]>> = {
  slider: ["slider", "slider"],
  calc: ["calc", "calculate"]
}

// Readable on both themes: the light shade has at least 4.5:1 contrast on white (orange 3.8:1), the dark one on #212121 and #121212
export const FORMAT_COLORS = {
  red: { light: "#D32F2F", dark: "#E57373" },
  orange: { light: "#E65100", dark: "#FF9800" },
  yellow: { light: "#8D6E00", dark: "#FDD835" },
  green: { light: "#2E7D32", dark: "#66BB6A" },
  teal: { light: "#00796B", dark: "#26A69A" },
  blue: { light: "#1976D2", dark: "#42A5F5" },
  purple: { light: "#9C27B0", dark: "#BA68C8" },
  pink: { light: "#D81B60", dark: "#F06292" },
  brown: { light: "#795548", dark: "#A1887F" },
  grey: { light: "#757575", dark: "#9E9E9E" }
} as const satisfies Record<string, { light: string, dark: string }>

export type FormatColor = keyof typeof FORMAT_COLORS

// The size levels as a factor of the note's text size; level 1 is the normal size
export const FORMAT_SIZES: readonly number[] = [0.8, 1, 1.25, 1.5, 2]

// Superscripts and subscripts are drawn this much smaller than the text around them
export const SCRIPT_SIZE = 0.75

/**
 * A slider's definition. A slider takes a line of its own; the value it is set to is kept on the device.
 */
export interface SliderDefinition {
  // The variable's name, in lower case
  name: string
  min: number
  // The default value
  value: number
  max: number
  step: number
}

/**
 * A piece of text with one look. Absent flags are off; an absent size is the normal size.
 * A separator line is a run of its own, with its hyphens as the text and no look.
 * A code block's text is its lines, without the line breaks after its opening tag and before its closing one.
 * A slider is a run of its own, with its label as the text and no look. A calculation is a run of its own with empty text, in the look around it.
 * A tick box is a run of its own with the text "[ ]" or "[x]", in the look around it. A table is a run of its own with empty text and no look.
 */
export interface FormatRun {
  text: string
  separator?: true
  bold?: true
  italic?: true
  underline?: true
  color?: FormatColor
  size?: number
  // Superscripts and subscripts, outermost first
  scripts?: FormatScript[]
  // Inside a line, or a box of lines of its own
  code?: "inline" | "block"
  slider?: SliderDefinition
  // A calculation's expression, as typed without the spaces around it
  calc?: string
  // The text a calculation shows when it fails, when its tag was closed
  fallback?: string
  // A tick box: where its "[" is in the text
  tick?: number
  table?: FormatTable
  // The address the text opens
  link?: string
  // The link's text named another site than its address: a run of its own with empty text and no look, for a message
  mismatch?: true
}

interface Range {
  start: number
  end: number
}

/**
 * An opening tag and the closing tag that pairs with it.
 * A slider or a calculation without a closing tag has an empty `close` right after its opening tag.
 */
export interface FormatPair {
  command: FormatCommand | ValueCommand
  // The colour name or the size level, in lower case, or the link's address
  value?: string
  open: Range
  close: Range
  // A code pair whose tags are alone on their lines
  block?: true
  slider?: SliderDefinition
  calc?: string
}

/**
 * A table in a text: from the start of its opening tag's line to the end of its closing tag's line.
 */
export interface TablePlace extends Range {
  options: TableOptions
  source: TableSource
}

interface Tag extends Range {
  command: FormatCommand | ValueCommand | "table"
  closing: boolean
  value?: string
  slider?: SliderDefinition
  calc?: string
  table?: TableOptions
}

// The commands whose opening tags need a value
const WITH_VALUE: ReadonlySet<Tag["command"]> = new Set<Tag["command"]>(["color", "size", "link", "slider", "calc"])

// Anything shaped like a tag on one line; readTags drops the ones that aren't valid. Names are ASCII letters only, so the C# port matches the same tags.
const TAG = /\$\{(\/?)([A-Z]+)(?:[:=]([^{}\n]*))?\}/gi

const COMMANDS = new Map<string, Tag["command"]>(Object.entries({ ...FORMAT_NAMES, ...VALUE_NAMES, table: ["table"] })
  .flatMap(([command, names]) => names.map(name => [name, command as Tag["command"]])))

// A tick box, or the text of one after a backslash; in a table's cell also a pipe after one
const TICK = /(\\?)\[([ x])(\\?)\]/gi
const TICK_OR_PIPE = /(\\?)\[([ x])(\\?)\]|\\\|/gi

// A slider's name, and its numbers: a decimal point, no exponent
const SLIDER_NAME = /^[A-Z]\w*$/i
const SLIDER_NUMBER = /^-?(?:\d+(?:\.\d+)?|\.\d+)$/

// A slider's numbers stay below this, so their decimals are exact
export const MAX_SLIDER_NUMBER = 1e15

// A slider's definition, `name/min/default/max[/step]`; undefined when it isn't valid
function readSlider(value: string): SliderDefinition | undefined {
  const parts = value.split("/").map(part => trimSpaces(part))
  const [name, ...numbers] = parts
  if (parts.length < 4 || parts.length > 5 || !SLIDER_NAME.test(name!) || !numbers.every(part => SLIDER_NUMBER.test(part))) {
    return undefined
  }

  // Adding zero turns -0 into 0
  const [min, initial, max, step = 1] = numbers.map(part => Number(part) + 0) as [number, number, number, number?]
  if ([min, initial, max, step].some(number => Math.abs(number) >= MAX_SLIDER_NUMBER) || min >= max || initial < min || initial > max || step <= 0) {
    return undefined
  }

  return { name: name!.toLowerCase(), min, value: initial, max, step }
}

// The value an opening tag of the command needs, a name in lower case; undefined when it isn't valid
function readValue(command: FormatCommand, value: string): string | undefined {
  if (command === "link") {
    const address = trimSpaces(value)
    return readAddressHost(address) === undefined ? undefined : address
  }

  const lower = value.toLowerCase()
  if (command === "color") {
    return Object.hasOwn(FORMAT_COLORS, lower) ? lower : undefined
  }

  // One of the FORMAT_SIZES levels
  return /^[0-4]$/.test(value) ? value : undefined
}

function readTags(text: string): Tag[] {
  const tags: Tag[] = []
  for (const match of text.matchAll(TAG)) {
    const [whole, slash, name, value] = match
    const command = COMMANDS.get(name!.toLowerCase())
    if (!command) {
      continue
    }

    const tag: Tag = { start: match.index, end: match.index + whole.length, command, closing: slash === "/" }
    if (command === "table" && !tag.closing) {
      tag.table = readTableOptions(value)
      if (!tag.table) {
        continue
      }
    } else if (tag.closing || !WITH_VALUE.has(command)) {
      // Closing tags and the other commands take no value
      if (value !== undefined) {
        continue
      }
    } else if (command === "slider") {
      tag.slider = value === undefined ? undefined : readSlider(value)
      if (!tag.slider) {
        continue
      }
    } else if (command === "calc") {
      // Whether the expression can be calculated shows only when it is
      tag.calc = value === undefined ? undefined : trimSpaces(value)
      if (!tag.calc) {
        continue
      }
    } else {
      tag.value = value === undefined ? undefined : readValue(command as FormatCommand, value)
      if (tag.value === undefined) {
        continue
      }
    }

    tags.push(tag)
  }

  return tags
}

/**
 * Whether the text may hold format tags: false means it is plain text.
 */
export function hasFormatTags(text: string): boolean {
  return text.includes("${")
}

/**
 * Whether the text holds something shaped like a tick box, with or without backslashes.
 */
export function mayHaveTick(text: string): boolean {
  return /\[[ x]\\?\]/i.test(text)
}

/**
 * Whether the text may hold format tags, a separator line, an address or a tick box: false means parseFormatted would give it back as one plain run.
 */
export function hasFormatting(text: string): boolean {
  return hasFormatTags(text) || text.includes("---") || mayHaveAddress(text) || mayHaveTick(text)
}

/**
 * Whether the text holds a code block.
 */
export function hasCodeBlock(text: string): boolean {
  return /\$\{code\}/i.test(text) && findFormatPairs(text).some(pair => pair.block)
}

/**
 * Whether the line, as typed, is a separator: three or more hyphens and nothing else.
 */
export function isSeparatorLine(line: string): boolean {
  return /^-{3,}$/.test(line)
}

// Where the separator lines are, without their line breaks
function findSeparators(text: string): Range[] {
  const separators: Range[] = []
  if (!text.includes("---")) {
    return separators
  }

  // Only "\n" ends a line, as in the C# port (a regex's multiline mode differs between the two)
  for (let start = 0; start <= text.length;) {
    let end = text.indexOf("\n", start)
    if (end === -1) {
      end = text.length
    }

    if (isSeparatorLine(text.slice(start, end))) {
      separators.push({ start, end })
    }

    start = end + 1
  }

  return separators
}

// Whether a code pair's tags are alone on their lines: the opening tag followed and the closing tag preceded by line breaks of their own
function isCodeBlock(text: string, open: Range, close: Range): boolean {
  return (open.start === 0 || text[open.start - 1] === "\n") && text[open.end] === "\n" &&
    close.start >= open.end + 2 && text[close.start - 1] === "\n" && (close.end === text.length || text[close.end] === "\n")
}

// For each tag the next one that could close it with only text between them: a code tag's next closing tag, and otherwise the next tag of the command (-1: none).
// It is one pass, because a search from every tag would take seconds in a text with thousands of unclosed ones.
function findNextTags(tags: readonly Tag[]): number[] {
  const next = tags.map(() => -1)
  const latest = new Map<Tag["command"], number>()
  for (let index = tags.length - 1; index >= 0; index--) {
    const { closing, command } = tags[index]!
    next[index] = latest.get(command) ?? -1
    if (command !== "code" || closing) {
      latest.set(command, index)
    }
  }

  return next
}

/**
 * The tags of the text that pair up, ordered by their opening tags. A code pair's text is raw, so the tags inside it pair with nothing.
 * The tags of tables aren't among them (see findTables).
 */
export function findFormatPairs(text: string): FormatPair[] {
  return findPairs(text).pairs
}

/**
 * The tables of the text.
 */
export function findTables(text: string): TablePlace[] {
  return mayHaveTable(text) ? findPairs(text).tables : []
}

/**
 * Where a pipe in the text of a table's cell is only a character, without a backslash: in code, in calculations and in tags.
 */
export function findPipeText(cell: string): Range[] {
  return hasFormatTags(cell) ? pairTags(cell).pairs.flatMap(pair => pipeTextOf(pair) ?? []) : []
}

// Sliders stay as text in a table, and so do the pipes in them
function pipeTextOf(pair: FormatPair): Range | undefined {
  if (pair.slider) {
    return undefined
  }

  return pair.command === "code" || pair.command === "calc" ? { start: pair.open.start, end: pair.close.end } : pair.open
}

function findPairs(text: string): { pairs: FormatPair[], tables: TablePlace[] } {
  if (!hasFormatTags(text)) {
    return { pairs: [], tables: [] }
  }

  const { pairs, tableTags } = pairTags(text)
  const { tables, sliders } = readTables(text, pairs, tableTags)
  const kept = sliders.size === 0 ? pairs : pairs.filter(pair => !sliders.has(pair))
  return { pairs: dropInvalidLinks(text, kept, tables), tables }
}

// The lines of a table's tags
interface TableTags {
  options: TableOptions
  open: Range
  close: Range
}

// The tags that belong together, in the order of the opening ones
function pairTags(text: string): { pairs: FormatPair[], tableTags: TableTags[] } {
  const open = new Map<FormatCommand, Tag[]>()
  const pairs: FormatPair[] = []
  // A closing tag ends the latest open table, so tables don't nest
  const tableTags: TableTags[] = []
  let openTable: { options: TableOptions, open: Range } | undefined
  const tags = readTags(text)
  const nextTags = findNextTags(tags)
  for (let index = 0; index < tags.length; index++) {
    const tag = tags[index]!
    if (tag.command === "code") {
      // An opening code tag pairs with the next closing one and skips the tags between; without one it stays as text
      const end = tag.closing ? -1 : nextTags[index]!
      if (end !== -1) {
        const close = tags[end]!
        const range = { open: { start: tag.start, end: tag.end }, close: { start: close.start, end: close.end } }
        pairs.push({ command: "code", ...range, ...(isCodeBlock(text, range.open, range.close) ? { block: true } : {}) })
        index = end
      }

      continue
    }

    if (tag.command === "slider" || tag.command === "calc") {
      // A closing tag without its opening one stays as text
      if (tag.closing) {
        continue
      }

      // The next tag of the command ends it when that is a closing tag on the same line; the tags between are text
      const next = nextTags[index]!
      const close = next === -1 ? undefined : tags[next]!
      const closed = close?.closing === true && !text.slice(tag.end, close.start).includes("\n")
      pairs.push({
        command: tag.command,
        ...(tag.slider ? { slider: tag.slider } : { calc: tag.calc }),
        open: { start: tag.start, end: tag.end },
        close: closed ? { start: close.start, end: close.end } : { start: tag.end, end: tag.end }
      })

      if (closed) {
        index = next
      }

      continue
    }

    if (tag.command === "table") {
      const line = lineAround(text, tag)
      if (line && tag.table) {
        openTable = { options: tag.table, open: line }
      } else if (line && openTable) {
        tableTags.push({ ...openTable, close: line })
        openTable = undefined
      }

      continue
    }

    let stack = open.get(tag.command)
    if (!tag.closing) {
      if (!stack) {
        open.set(tag.command, stack = [])
      }

      stack.push(tag)
      continue
    }

    const opener = stack?.pop()
    if (opener) {
      pairs.push({ command: tag.command, value: opener.value, open: { start: opener.start, end: opener.end }, close: { start: tag.start, end: tag.end } })
    }
  }

  return { pairs: pairs.toSorted((a, b) => a.open.start - b.open.start), tableTags }
}

// The tables between the tags, and the sliders inside them, which stay as text. Lines with code that runs over a line break are no table.
function readTables(text: string, pairs: readonly FormatPair[], tags: readonly TableTags[]) {
  const tables: TablePlace[] = []
  const sliders = new Set<FormatPair>()
  let next = 0
  for (const { options, open, close } of tags) {
    while (next < pairs.length && pairs[next]!.open.start < open.end) {
      next++
    }

    // Pipes in code, in calculations and in the tags themselves are text
    const raw: Range[] = []
    const inside: FormatPair[] = []
    let isValid = true
    for (; next < pairs.length && pairs[next]!.open.start < close.start; next++) {
      const pair = pairs[next]!
      const range = pipeTextOf(pair)
      if (range) {
        raw.push(range)
        isValid &&= !text.slice(range.start, range.end).includes("\n")
      } else {
        inside.push(pair)
      }
    }

    const source = isValid ? readTable(text, open.end + 1, close.start, raw) : undefined
    if (source) {
      tables.push({ start: open.start, end: close.end, options, source })
      for (const pair of inside) {
        sliders.add(pair)
      }
    }
  }

  return { tables, sliders }
}

// Where the cells of the tables start, and the tables themselves start and end: a link never goes over one of these places
function findBorders(tables: readonly TablePlace[]): number[] {
  return tables.flatMap(({ start, end, source }) => [start, ...source.rows.flatMap(row => row.cells.map(cell => cell.start)), end])
}

// How many of the sorted places are at or before the position
function countUpTo(places: readonly number[], position: number): number {
  let low = 0
  let high = places.length
  while (low < high) {
    const middle = (low + high) >> 1
    if (places[middle]! <= position) {
      low = middle + 1
    } else {
      high = middle
    }
  }

  return low
}

// Without the link pairs that show nothing, that hold a slider, a calculation, a code block or another link, or that leave their cell of a table: their tags stay as text
function dropInvalidLinks(text: string, pairs: FormatPair[], tables: readonly TablePlace[]): FormatPair[] {
  const dropped = new Set<FormatPair>()
  const borders = findBorders(tables)
  const tags = pairs
    .flatMap(pair => [{ pair, opens: true, start: pair.open.start, end: pair.open.end }, { pair, opens: false, start: pair.close.start, end: pair.close.end }])
    .toSorted((a, b) => a.start - b.start)

  // Backwards, so the links inside a link are checked before it
  for (let index = tags.length - 1; index >= 0; index--) {
    const { pair, opens } = tags[index]!
    if (pair.command !== "link" || !opens) {
      continue
    }

    if (countUpTo(borders, pair.open.start) !== countUpTo(borders, pair.close.start)) {
      dropped.add(pair)
      continue
    }

    // The tags inside don't show. Formats closed inside the link may have been opened before it.
    let position = pair.open.end
    let shown = ""
    for (let next = index + 1; tags[next]!.start < pair.close.start; next++) {
      const tag = tags[next]!
      if (dropped.has(tag.pair)) {
        continue
      }

      if (tag.opens && (isValuePair(tag.pair) || tag.pair.command === "link" || tag.pair.block)) {
        dropped.add(pair)
        break
      }

      shown += text.slice(position, tag.start)
      position = tag.end
    }

    if (!dropped.has(pair) && isBlank(shown + text.slice(position, pair.close.start))) {
      dropped.add(pair)
    }
  }

  return dropped.size === 0 ? pairs : pairs.filter(pair => !dropped.has(pair))
}

// The look of text inside the given pairs, in the order they were opened: a later colour or size wins
function styleOf(active: readonly FormatPair[]): Omit<FormatRun, "text"> {
  const style: Omit<FormatRun, "text"> = {}
  const scripts: FormatScript[] = []
  for (const pair of active) {
    switch (pair.command) {
      case "bold": {
        style.bold = true
        break
      }
      case "italic": {
        style.italic = true
        break
      }
      case "underline": {
        style.underline = true
        break
      }
      case "color": {
        style.color = pair.value as FormatColor
        break
      }
      case "size": {
        style.size = Number(pair.value)
        break
      }
      case "code": {
        style.code = pair.block ? "block" : "inline"
        break
      }
      case "link": {
        style.link = pair.value
        break
      }
      case "power":
      case "subscript": {
        scripts.push(pair.command)
        break
      }
      // Sliders and calculations are runs of their own and give no look
      default: {
        break
      }
    }
  }

  if (scripts.length > 0) {
    style.scripts = scripts
  }

  return style
}

// Code blocks never join, even each other
function sameStyle(a: Omit<FormatRun, "text">, b: Omit<FormatRun, "text">) {
  return a.code !== "block" && a.code === b.code && a.bold === b.bold && a.italic === b.italic && a.underline === b.underline && a.color === b.color && a.size === b.size &&
    a.link === b.link && (a.scripts ?? []).join(",") === (b.scripts ?? []).join(",")
}

// Whether text can join the run
function isJoinable(run: FormatRun) {
  return !run.separator && !run.slider && run.calc === undefined && run.tick === undefined && !run.table
}

// A place that parseFormatted's sweep passes: a tag, a slider or a calculation, or what is between two cells of a table
interface SweepStep extends Range {
  pass: () => void
}

/**
 * Whether the pair is a slider or a calculation: its tags and the text between them are one run.
 */
export function isValuePair(pair: FormatPair): boolean {
  return pair.command === "slider" || pair.command === "calc"
}

// The lines that aren't in one of the ranges; both are in order
function linesOutside(lines: readonly Range[], ranges: readonly Range[]): Range[] {
  let next = 0
  return lines.filter(line => {
    while (next < ranges.length && ranges[next]!.end < line.end) {
      next++
    }

    return next === ranges.length || line.start < ranges[next]!.start
  })
}

/**
 * The text as runs of one look each, without the tags that pair up, and with each separator line, slider, calculation, tick box and table as a run of its own.
 * Text without any of them is one run; empty text has none.
 */
export function parseFormatted(text: string): FormatRun[] {
  const { pairs, tables } = findPairs(text)
  const codes = pairs.filter(pair => pair.command === "code").map(pair => ({ start: pair.open.end, end: pair.close.start }))
  // Hyphens inside code are text, and those inside a table belong to it
  const separators = linesOutside(linesOutside(findSeparators(text), codes), tables)
  if (pairs.length === 0 && tables.length === 0 && separators.length === 0 && !mayHaveAddress(text) && !mayHaveTick(text)) {
    return text === "" ? [] : [{ text }]
  }

  const runs: FormatRun[] = []
  // Where the next runs go: the text's own, or those of the table's cell the sweep is in
  let target = runs
  const active: FormatPair[] = []
  // The look and the link of the active pairs, until one of them changes
  let current: { style: Omit<FormatRun, "text">, link?: FormatPair } | undefined
  // The link pair or the plain address that each link's run belongs to: runs of two links never join
  const links = new Map<FormatRun, Range | FormatPair>()
  function addRun(part: string, style: Omit<FormatRun, "text">, link?: Range | FormatPair) {
    if (part === "") {
      return
    }

    const last = target.at(-1)
    if (last && isJoinable(last) && sameStyle(last, style) && links.get(last) === link) {
      last.text += part
      return
    }

    const run: FormatRun = { text: part, ...style }
    target.push(run)
    if (link) {
      links.set(run, link)
    }
  }

  // Text outside code and addresses: its tick boxes, which a link's text shows as typed, and what backslashes stand before
  function addTicks(start: number, end: number, style: Omit<FormatRun, "text">, link?: FormatPair) {
    const part = text.slice(start, end)
    let position = 0
    for (const match of part.matchAll(target === runs ? TICK : TICK_OR_PIPE)) {
      const [whole, before, mark, after] = match
      addRun(part.slice(position, match.index), style, link)
      if (mark === undefined) {
        addRun("|", style, link)
      } else if (before !== "" || after !== "") {
        addRun(`[${mark}]`, style, link)
      } else if (link) {
        addRun(whole, style, link)
      } else {
        target.push({ text: mark === " " ? "[ ]" : "[x]", ...style, tick: start + match.index })
      }

      position = match.index + whole.length
    }

    addRun(part.slice(position), style, link)
  }

  // Plain addresses are links of their own, except in code and in a link's text
  function addText(start: number, end: number) {
    if (start >= end) {
      return
    }

    current ??= { style: styleOf(active), link: active.findLast(pair => pair.command === "link") }
    const { style, link } = current
    if (style.code) {
      addRun(text.slice(start, end), style, link)
      return
    }

    let position = start
    for (const address of link ? [] : findAddresses(text.slice(start, end))) {
      const url = text.slice(start + address.start, start + address.end)
      addTicks(position, start + address.start, style)
      addRun(url, { ...style, link: url }, address)
      position = start + address.end
    }

    addTicks(position, end, style, link)
  }

  // The text from start to end, which holds no paired tag. A separator line holds no tag at all, so each one is inside one such stretch.
  let nextSeparator = 0
  function add(start: number, end: number) {
    for (let separator = separators[nextSeparator]; separator && separator.start < end; separator = separators[++nextSeparator]) {
      addText(start, separator.start)
      target.push({ text: text.slice(separator.start, separator.end), separator: true })
      start = separator.end
    }

    addText(start, end)
  }

  // The text between a value pair's tags is a slider's label, or what a calculation shows when it fails
  function addValue(pair: FormatPair) {
    const inner = text.slice(pair.open.end, pair.close.start)
    if (pair.slider) {
      target.push({ text: inner, slider: pair.slider })
    } else {
      target.push({ text: "", ...styleOf(active), calc: pair.calc!, ...(pair.close.end > pair.open.end ? { fallback: inner } : {}) })
    }
  }

  // A code block's tags take the line breaks inside the block with them; a slider or a calculation is one stretch
  const steps = pairs.flatMap((pair): SweepStep[] => isValuePair(pair)
    ? [{ start: pair.open.start, end: pair.close.end, pass: () => addValue(pair) }]
    : [
        {
          start: pair.open.start,
          end: pair.open.end + (pair.block ? 1 : 0),
          pass: () => {
            active.push(pair)
            current = undefined
          }
        },
        {
          start: pair.close.start - (pair.block ? 1 : 0),
          end: pair.close.end,
          pass: () => {
            active.splice(active.lastIndexOf(pair), 1)
            current = undefined
          }
        }
      ])

  // Everything in a table that isn't in a cell is passed over: its tags, the pipes with the spaces around them, and the lines of hyphens
  const cellRuns: FormatRun[][] = []
  for (const { start, end, options, source } of tables) {
    const table: FormatTable = { ...options, header: source.header, aligns: source.aligns, rows: [] }
    if (source.headerColumn) {
      table.headerColumn = true
    }

    if (source.merges.length > 0) {
      table.merges = source.merges
    }

    const mergeAt = mergeFinder(source.merges)
    let from = start
    let enter = () => {
      runs.push({ text: "", table })
    }
    for (const [rowIndex, row] of source.rows.entries()) {
      const cells = row.cells.map((): FormatRun[] => [])
      table.rows.push(row.line ? { line: true, cells } : { cells })
      for (const [index, cell] of row.cells.entries()) {
        const before = enter
        const typed = cell.end - cell.start === 2 && text[cell.start] === "\\" && isMark(text[cell.start + 1])
        steps.push({
          start: from,
          // The mark of a covered cell shows nothing, and neither does the backslash before one that is only a character
          end: isCovered(mergeAt(rowIndex, index), rowIndex, index) ? cell.end : cell.start + (typed ? 1 : 0),
          pass: () => {
            before()
            target = cells[index]!
          }
        })
        from = cell.end
        enter = () => {}
      }

      cellRuns.push(...cells)
    }

    steps.push({
      start: from,
      end,
      pass: () => {
        target = runs
      }
    })
  }

  let position = 0
  for (const step of steps.toSorted((a, b) => a.start - b.start)) {
    add(position, step.start)
    step.pass()
    position = step.end
  }

  add(position, text.length)
  if (!pairs.some(pair => pair.command === "link")) {
    return runs
  }

  for (const cell of cellRuns) {
    if (cell.some(run => run.link !== undefined)) {
      cell.splice(0, cell.length, ...hideMismatches(cell, links))
    }
  }

  return hideMismatches(runs, links)
}

// The runs, with one empty run in place of a link whose text names another site than its address. A plain address always names its own.
function hideMismatches(runs: readonly FormatRun[], links: ReadonlyMap<FormatRun, Range | FormatPair>): FormatRun[] {
  // What the runs show together: a link's text may be only a part of an address. A calculation counts as a digit, whatever it shows.
  const texts = runs.map(run => run.separator || run.slider || run.table ? "\n" : (run.calc === undefined ? run.text : "0"))
  const sites = findNamedSites(texts.join(""))
  const result: FormatRun[] = []
  let position = 0
  let site = 0
  for (let index = 0; index < runs.length;) {
    const run = runs[index]!
    const link = links.get(run)
    const isPair = link !== undefined && "command" in link
    // The link's last run. A separator inside a link's text has no link of its own.
    let last = index
    for (let other = index + 1; isPair && other < runs.length && (links.get(runs[other]!) === link || runs[other]!.separator); other++) {
      last = links.get(runs[other]!) === link ? other : last
    }

    const start = position
    const next = last + 1
    position += texts.slice(index, next).join("").length

    // Every site the link touches must fit it, also one that only runs into it from the text around it. Those that end before it can't touch a later link either.
    while (site < sites.length && sites[site]!.end <= start) {
      site++
    }

    let mismatch = false
    const host = isPair ? readAddressHost(run.link!)! : ""
    for (let other = site; isPair && !mismatch && other < sites.length && sites[other]!.start < position; other++) {
      mismatch = !fitsHost(sites[other]!.host, host)
    }

    if (mismatch) {
      result.push({ text: "", link: run.link, mismatch: true })
    } else {
      result.push(...runs.slice(index, next))
    }

    index = next
  }

  return result
}

// Whether the text may hold a slider
function mayHaveSlider(text: string): boolean {
  return /\$\{slider/i.test(text)
}

// Whether the text may hold a table
function mayHaveTable(text: string): boolean {
  return /\$\{table/i.test(text)
}

/**
 * Whether the text holds a table.
 */
export function hasTable(text: string): boolean {
  return findTables(text).length > 0
}

/**
 * The text with one of its tick boxes ticked, or unticked.
 * @param tick Where the box's "[" is, as its run says; the text stays the same when there is none.
 */
export function toggleTick(text: string, tick: number): string {
  const box = text.slice(tick, tick + 3)
  return /^\[[ x]\]$/i.test(box) ? `${text.slice(0, tick)}${box === "[ ]" ? "[x]" : "[ ]"}${text.slice(tick + 3)}` : text
}

/**
 * Whether the text holds a slider.
 */
export function hasSlider(text: string): boolean {
  return mayHaveSlider(text) && findFormatPairs(text).some(pair => pair.slider)
}

/**
 * Whether the name can name a slider: ASCII letters, digits and _, starting with a letter.
 */
export function isSliderName(name: string): boolean {
  return SLIDER_NAME.test(name)
}

/**
 * Whether the text is a slider and nothing else: a checklist entry like that is drawn without its checkbox.
 */
export function isSliderOnly(text: string): boolean {
  if (!/^\$\{slider/i.test(text)) {
    return false
  }

  const runs = parseFormatted(text)
  return runs.length === 1 && runs[0]!.slider !== undefined
}

/**
 * The sliders of a note's texts by name: the first slider of a name defines it. Sliders inside code are text.
 */
export function findSliders(texts: Iterable<string>): Map<string, SliderDefinition> {
  const sliders = new Map<string, SliderDefinition>()
  for (const text of texts) {
    if (!mayHaveSlider(text)) {
      continue
    }

    for (const pair of findFormatPairs(text)) {
      if (pair.slider && !sliders.has(pair.slider.name)) {
        sliders.set(pair.slider.name, pair.slider)
      }
    }
  }

  return sliders
}

/**
 * The opening tag the editor's buttons write: the short spelling, with the value after a colon.
 */
export function openingTag(command: FormatCommand, value?: string): string {
  return `\${${FORMAT_NAMES[command][0]}${value === undefined ? "" : `:${value}`}}`
}

export function closingTag(command: FormatCommand): string {
  return `\${/${FORMAT_NAMES[command][0]}}`
}
