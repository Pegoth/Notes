/**
 * Text formatting: `${name}` or `${name:value}` (also `${name=value}`) opens a format and `${/name}` closes it.
 * A closing tag closes the latest open tag of the same command; tags that don't pair up stay as text.
 * A line of three or more hyphens and nothing else is a separator.
 * Code is raw: `${code}` pairs with the next `${/code}`, and the tags and separators between them are text. With both tags alone on their lines it is a block.
 * A slider (`${slider:name/min/default/max[/step]}`) and a calculation (`${calc:expression}`) need no closing tag. A closing tag on the same line, with no other tag of
 * the command before it, ends the slider's label or the text shown when the calculation fails; the tags between are text, as in code.
 * Notes.Droid/Formatting/TextFormat.cs is a port of this file: both are checked against textFormat.cases.json.
 */

export type FormatCommand = "color" | "bold" | "italic" | "underline" | "size" | "power" | "subscript" | "code"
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
  code: ["code", "code"]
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
  // The colour name or the size level, in lower case
  value?: string
  open: Range
  close: Range
  // A code pair whose tags are alone on their lines
  block?: true
  slider?: SliderDefinition
  calc?: string
}

interface Tag extends Range {
  command: FormatCommand | ValueCommand
  closing: boolean
  value?: string
  slider?: SliderDefinition
  calc?: string
}

// Anything shaped like a tag on one line; readTags drops the ones that aren't valid. Names are ASCII letters only, so the C# port matches the same tags.
const TAG = /\$\{(\/?)([A-Z]+)(?:[:=]([^{}\n]*))?\}/gi

const COMMANDS = new Map<string, FormatCommand | ValueCommand>(Object.entries({ ...FORMAT_NAMES, ...VALUE_NAMES })
  .flatMap(([command, names]) => names.map(name => [name, command as FormatCommand | ValueCommand])))

// A slider's name, and its numbers: a decimal point, no exponent
const SLIDER_NAME = /^[A-Z]\w*$/i
const SLIDER_NUMBER = /^-?(?:\d+(?:\.\d+)?|\.\d+)$/

// A slider's numbers stay below this, so their decimals are exact
export const MAX_SLIDER_NUMBER = 1e15

// Spaces, tabs and no-break spaces around a value; spelled out, because trimming differs between JavaScript and .NET
function trimSpaces(value: string): string {
  return value.replaceAll(/^[ \t\u00A0]+|[ \t\u00A0]+$/g, "")
}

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

// The value an opening tag of the command needs, in lower case; undefined when it isn't valid
function readValue(command: FormatCommand, value: string): string | undefined {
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
    if (tag.closing || (command !== "color" && command !== "size" && command !== "slider" && command !== "calc")) {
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
      tag.value = value === undefined ? undefined : readValue(command, value)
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
 * Whether the text may hold format tags or a separator line: false means parseFormatted would give it back as one plain run.
 */
export function hasFormatting(text: string): boolean {
  return hasFormatTags(text) || text.includes("---")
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

/**
 * The tags of the text that pair up, ordered by their opening tags. A code pair's text is raw, so the tags inside it pair with nothing.
 */
export function findFormatPairs(text: string): FormatPair[] {
  if (!hasFormatTags(text)) {
    return []
  }

  const open = new Map<FormatCommand, Tag[]>()
  const pairs: FormatPair[] = []
  const tags = readTags(text)
  for (let index = 0; index < tags.length; index++) {
    const tag = tags[index]!
    if (tag.command === "code") {
      // An opening code tag pairs with the next closing one and skips the tags between; without one it stays as text
      const end = tag.closing ? -1 : tags.findIndex((other, at) => at > index && other.command === "code" && other.closing)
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
      const next = tags.findIndex((other, at) => at > index && other.command === tag.command)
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

  return pairs.toSorted((a, b) => a.open.start - b.open.start)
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
    (a.scripts ?? []).join(",") === (b.scripts ?? []).join(",")
}

// Where parseFormatted's sweep opens or closes a pair, or puts a slider or a calculation
interface SweepTag extends Range {
  pair: FormatPair
  kind: "opening" | "closing" | "value"
}

/**
 * Whether the pair is a slider or a calculation: its tags and the text between them are one run.
 */
export function isValuePair(pair: FormatPair): boolean {
  return pair.command === "slider" || pair.command === "calc"
}

/**
 * The text as runs of one look each, without the tags that pair up, and with each separator line, slider and calculation as a run of its own.
 * Text without tags and separators is one run; empty text has none.
 */
export function parseFormatted(text: string): FormatRun[] {
  const pairs = findFormatPairs(text)
  const codes = pairs.filter(pair => pair.command === "code")
  // Hyphens inside code are text
  const separators = findSeparators(text).filter(line => !codes.some(code => code.open.end <= line.start && line.end <= code.close.start))
  if (pairs.length === 0 && separators.length === 0) {
    return text === "" ? [] : [{ text }]
  }

  // A code block's tags take the line breaks inside the block with them; a slider or a calculation is one stretch
  const tags = pairs
    .flatMap((pair): SweepTag[] => isValuePair(pair)
      ? [{ start: pair.open.start, end: pair.close.end, pair, kind: "value" }]
      : [
          { start: pair.open.start, end: pair.open.end + (pair.block ? 1 : 0), pair, kind: "opening" },
          { start: pair.close.start - (pair.block ? 1 : 0), end: pair.close.end, pair, kind: "closing" }
        ])
    .toSorted((a, b) => a.start - b.start)

  const runs: FormatRun[] = []
  const active: FormatPair[] = []
  function addText(part: string) {
    if (part === "") {
      return
    }

    const style = styleOf(active)
    const last = runs.at(-1)
    if (last && !last.separator && !last.slider && last.calc === undefined && sameStyle(last, style)) {
      last.text += part
    } else {
      runs.push({ text: part, ...style })
    }
  }

  // The text from start to end, which holds no paired tag. A separator line holds no tag at all, so each one is inside one such stretch.
  let nextSeparator = 0
  function add(start: number, end: number) {
    for (let separator = separators[nextSeparator]; separator && separator.start < end; separator = separators[++nextSeparator]) {
      addText(text.slice(start, separator.start))
      runs.push({ text: text.slice(separator.start, separator.end), separator: true })
      start = separator.end
    }

    addText(text.slice(start, end))
  }

  // The text between a value pair's tags is a slider's label, or what a calculation shows when it fails
  function addValue(pair: FormatPair) {
    const inner = text.slice(pair.open.end, pair.close.start)
    if (pair.slider) {
      runs.push({ text: inner, slider: pair.slider })
    } else {
      runs.push({ text: "", ...styleOf(active), calc: pair.calc!, ...(pair.close.end > pair.open.end ? { fallback: inner } : {}) })
    }
  }

  let position = 0
  for (const tag of tags) {
    add(position, tag.start)
    switch (tag.kind) {
      case "opening": {
        active.push(tag.pair)
        break
      }
      case "closing": {
        active.splice(active.lastIndexOf(tag.pair), 1)
        break
      }
      case "value": {
        addValue(tag.pair)
        break
      }
    }

    position = tag.end
  }

  add(position, text.length)
  return runs
}

// Whether the text may hold a slider
function mayHaveSlider(text: string): boolean {
  return /\$\{slider/i.test(text)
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
