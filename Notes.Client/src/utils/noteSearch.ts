import type { ChecklistItemData } from "@/models/api.ts"
import type { NoteFields } from "@/sync/merge.ts"
import { toRaw } from "vue"
import { hasFormatting, parseFormatted } from "./textFormat.ts"

type SearchableNote = Pick<NoteFields, "title" | "type" | "text" | "items">

// A letter or a digit that starts a word
const WORD_START = /(?<![\p{L}\p{N}])[\p{L}\p{N}]/gu

/**
 * Lower case without accents, so "Bevásárlás" is found by "bevasarlas". Each character stays one character, apart from the few that NFD splits into more than one letter.
 */
export function foldText(text: string): string {
  return text.normalize("NFD").replaceAll(/\p{M}/gu, "").toLowerCase()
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
 * The fewest errors (a missing, extra or wrong character, or two swapped ones) between the term and some text that starts at `start`,
 * if it is at most `maxErrors`; otherwise undefined.
 */
function errorsAt(text: string, start: number, term: string, maxErrors: number): number | undefined {
  const m = term.length
  // Columns of the edit distance table: rows are the term's characters, columns the text's from `start`
  let before = Array.from({ length: m + 1 }, () => Infinity)
  let previous = Array.from({ length: m + 1 }, (_, i) => i)
  let best = Infinity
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

    best = Math.min(best, current[m]!)
    // No later column can get back under the limit once two in a row are over it (a swap looks back two columns)
    if (lowest > maxErrors && Math.min(...previous) > maxErrors) {
      break
    }

    before = previous
    previous = current
  }

  return best <= maxErrors ? best : undefined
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
    if (errorsAt(text, match.index, term, maxErrors) !== undefined) {
      return true
    }
  }

  return false
}

// The text a note shows, without format tags and separator lines
function shownText(text: string): string {
  return hasFormatting(text)
    ? parseFormatted(text).filter(run => !run.separator).map(run => run.text).join("")
    : text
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
