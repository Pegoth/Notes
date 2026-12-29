import type { ChecklistItemData } from "@/models/api.ts"
import type { NoteFields } from "@/sync/merge.ts"
import { toRaw } from "vue"
import { type FormatRun, hasFormatting, parseFormatted } from "./textFormat.ts"

type SearchableNote = Pick<NoteFields, "title" | "type" | "text" | "items">

// A letter or a digit that starts a word
const WORD_START = /(?<![\p{L}\p{N}])[\p{L}\p{N}]/gu
const WORD_CHAR = /[\p{L}\p{N}]/u

/**
 * A part of a text, from `start` up to `end`.
 */
export interface TextRange {
  start: number
  end: number
}

/**
 * A piece of a text, and whether it is a match.
 */
export interface TextPiece {
  text: string
  match: boolean
}

// The folds of the characters outside ASCII seen so far
const foldedChars = new Map<string, string>()

// A character in lower case without accents: usually one character, none for a lone accent, more for the few that NFD splits into more than one letter
function foldChar(char: string): string {
  const code = char.codePointAt(0)!
  if (code < 128) {
    return code >= 65 && code <= 90 ? String.fromCodePoint(code + 32) : char
  }

  let folded = foldedChars.get(char)
  if (folded === undefined) {
    folded = char.normalize("NFD").replaceAll(/\p{M}/gu, "").toLowerCase()
    foldedChars.set(char, folded)
  }

  return folded
}

/**
 * Lower case without accents, so "Bevásárlás" is found by "bevasarlas". Folded character by character, so a match in it maps back to the text (`findMatches`).
 */
export function foldText(text: string): string {
  let folded = ""
  for (const char of text) {
    folded += foldChar(char)
  }

  return folded
}

// The folded text, with where each of its characters came from in the text
function foldWithMap(text: string) {
  let folded = ""
  const starts: number[] = []
  const ends: number[] = []
  let index = 0
  for (const char of text) {
    const part = foldChar(char)
    for (let i = 0; i < part.length; i++) {
      starts.push(index)
      ends.push(index + char.length)
    }

    // A lone accent belongs to the letter before it, so a match never ends between the two
    if (part === "" && ends.length > 0) {
      ends[ends.length - 1] = index + char.length
    }

    folded += part
    index += char.length
  }

  return { folded, starts, ends }
}

/**
 * The search terms of a filter: its words, folded. A note must contain every one.
 */
export function parseQuery(query: string): string[] {
  return foldText(query).split(/\s+/).filter(term => term !== "")
}

/**
 * How many typing errors a term may have: none in short ones, which would match too much.
 */
export function allowedErrors(term: string): number {
  if (term.length >= 9) {
    return 2
  }

  return term.length >= 5 ? 1 : 0
}

/**
 * Where the text that starts at `start` and has the fewest errors from the term (a missing, extra or wrong character, or two swapped ones) ends,
 * the longest such text when there are several, if it has at most `maxErrors`; otherwise undefined.
 */
function fuzzyMatchEnd(text: string, start: number, term: string, maxErrors: number): number | undefined {
  const m = term.length
  // Columns of the edit distance table: rows are the term's characters, columns the text's from `start`
  let before = Array.from({ length: m + 1 }, () => Infinity)
  let previous = Array.from({ length: m + 1 }, (_, i) => i)
  let best = Infinity
  let bestEnd = start
  const end = Math.min(text.length, start + m + maxErrors)
  for (let j = 1; start + j <= end; j++) {
    const char = text[start + j - 1]
    const current = [j]
    let lowest = j
    for (let i = 1; i <= m; i++) {
      let value = Math.min(previous[i]! + 1, current[i - 1]! + 1, previous[i - 1]! + (term[i - 1] === char ? 0 : 1))
      if (i > 1 && j > 1 && term[i - 1] === text[start + j - 2] && term[i - 2] === char) {
        value = Math.min(value, before[i - 2]! + 1)
      }

      current.push(value)
      lowest = Math.min(lowest, value)
    }

    if (current[m]! <= best) {
      best = current[m]!
      bestEnd = start + j
    }

    // No later column can get back under the limit once two in a row are over it (a swap looks back two columns)
    if (lowest > maxErrors && Math.min(...previous) > maxErrors) {
      break
    }

    before = previous
    previous = current
  }

  return best <= maxErrors ? bestEnd : undefined
}

/**
 * Whether the folded text contains the term: anywhere as typed, or with a few typing errors from the start of a word.
 */
export function containsTerm(text: string, term: string): boolean {
  if (text.includes(term)) {
    return true
  }

  const maxErrors = allowedErrors(term)
  if (maxErrors === 0) {
    return false
  }

  for (const match of text.matchAll(WORD_START)) {
    if (fuzzyMatchEnd(text, match.index, term, maxErrors) !== undefined) {
      return true
    }
  }

  return false
}

/**
 * Where the terms (from `parseQuery`) are in the text, as `containsTerm` finds them, sorted and without overlaps. A match with typing errors goes on to the end of its word.
 */
export function findMatches(text: string, terms: readonly string[]): TextRange[] {
  if (terms.length === 0 || text === "") {
    return []
  }

  const { folded, starts, ends } = foldWithMap(text)
  const found: TextRange[] = []
  for (const term of terms) {
    for (let at = folded.indexOf(term); at !== -1; at = folded.indexOf(term, at + 1)) {
      found.push({ start: at, end: at + term.length })
    }

    const maxErrors = allowedErrors(term)
    if (maxErrors === 0) {
      continue
    }

    for (const match of folded.matchAll(WORD_START)) {
      let end = fuzzyMatchEnd(folded, match.index, term, maxErrors)
      if (end !== undefined) {
        while (end < folded.length && WORD_CHAR.test(folded[end]!)) {
          end++
        }

        found.push({ start: match.index, end })
      }
    }
  }

  // Back to the text's own positions, with overlapping and touching matches joined
  const ranges: TextRange[] = []
  for (const range of found.toSorted((a, b) => a.start - b.start)) {
    const start = starts[range.start]!
    const end = ends[range.end - 1]!
    const last = ranges.at(-1)
    if (last && start <= last.end) {
      last.end = Math.max(last.end, end)
    } else {
      ranges.push({ start, end })
    }
  }

  return ranges
}

/**
 * The text cut at the ranges (sorted, without overlaps), each piece marked whether it is a match. Empty pieces are left out.
 */
export function splitByRanges(text: string, ranges: readonly TextRange[]): TextPiece[] {
  const pieces: TextPiece[] = []
  let position = 0
  for (const range of ranges) {
    if (range.start > position) {
      pieces.push({ text: text.slice(position, range.start), match: false })
    }

    if (range.end > range.start) {
      pieces.push({ text: text.slice(range.start, range.end), match: true })
    }

    position = Math.max(position, range.end)
  }

  if (position < text.length) {
    pieces.push({ text: text.slice(position), match: false })
  }

  return pieces
}

/**
 * The ranges that fall in a part of a text, from `start` up to `end`, cut to it and counted from its start: the matches in one run of formatted text.
 */
export function rangesWithin(ranges: readonly TextRange[], start: number, end: number): TextRange[] {
  return ranges
    .filter(range => range.end > start && range.start < end)
    .map(range => ({ start: Math.max(range.start, start) - start, end: Math.min(range.end, end) - start }))
}

// The text a note shows, without format tags and separator lines; a slider shows its label, which may be formatted too
function shownText(text: string): string {
  return hasFormatting(text) ? shownRuns(parseFormatted(text)) : text
}

// A table's rows are lines, with a space between the cells
function shownRuns(runs: readonly FormatRun[]): string {
  return runs
    .filter(run => !run.separator)
    .map(run => run.table
      ? run.table.rows.map(row => row.cells.map(cell => shownRuns(cell)).join(" ")).join("\n")
      : (run.slider ? shownText(run.text) : run.text))
    .join("")
}

// Every entry, the children of collapsed ones too
function entryTexts(items: readonly ChecklistItemData[], texts: string[]) {
  for (const item of items) {
    texts.push(shownText(item.text))
    entryTexts(item.children, texts)
  }

  return texts
}

// A note record changes into a new object, so its searchable text is worked out once per version
const searchableTexts = new WeakMap<object, string>()

/**
 * The title and the content a note shows, folded.
 */
export function searchableText(note: SearchableNote): string {
  const raw = toRaw(note)
  let text = searchableTexts.get(raw)
  if (text === undefined) {
    const body = raw.type === "Text" ? shownText(raw.text ?? "") : entryTexts(raw.items ?? [], []).join("\n")
    text = foldText(`${raw.title}\n${body}`)
    searchableTexts.set(raw, text)
  }

  return text
}

/**
 * Whether the note contains every term (from `parseQuery`) in its title or content.
 */
export function noteMatches(note: SearchableNote, terms: readonly string[]): boolean {
  if (terms.length === 0) {
    return true
  }

  const text = searchableText(note)
  return terms.every(term => containsTerm(text, term))
}
