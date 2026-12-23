import { diffIndices } from "node-diff3"
import { tokens } from "@/utils/noteDiff.ts"

/**
 * A stretch of two versions of a text, from and to in both: the same in both, or changed. The regions of a comparison cover both texts.
 */
interface Region {
  start: number
  end: number
  newStart: number
  newEnd: number
  shared: boolean
}

// Comparing takes as many steps as there are pairs of pieces, at worst; beyond this only the start and the end of the text are compared
const MAX_PAIRS = 4_000_000
const lines = (text: string) => text === "" ? [] : text.split(/(?<=\n)/)
const hasWord = (text: string) => /[\p{L}\p{N}]/u.test(text)

/**
 * Makes an edit in a newer version of the text it was made in, so what the newer version brought stays:
 * - The new characters go where they were typed, seen from the text around them.
 * - Only characters that both versions have are deleted. A word or line that the newer version replaced stays when the edit deleted the old one.
 * @param before The text the edit was made in.
 * @param after The text after the edit.
 * @param current The newer version of `before`.
 */
export function rebaseEdit(before: string, after: string, current: string): string {
  if (before === current) {
    return after
  }
  if (before === after) {
    return current
  }

  const { start, end, inserted } = findEdit(before, after)
  const regions = compare(before, current)
  const at = mapOffset(before, current, regions, start, start === end ? undefined : "next")

  let result = current.slice(0, at) + inserted
  let position = at
  for (const deleted of deletions(before, regions, start, end)) {
    result += current.slice(position, deleted.start)
    position = deleted.end
  }

  return result + current.slice(position)
}

/**
 * Where a selection is in a newer version of its text: around the same characters. A caret stays behind the character before it, or at the start of its line.
 */
export function rebaseSelection(before: string, current: string, start: number, end: number): { start: number, end: number } {
  const regions = compare(before, current)
  if (start === end) {
    const at = mapOffset(before, current, regions, start)
    return { start: at, end: at }
  }

  const newStart = mapOffset(before, current, regions, start, "next")
  return { start: newStart, end: Math.max(newStart, mapOffset(before, current, regions, end, "previous")) }
}

/**
 * The one replacement that made `after` out of `before`. Deleting "two " from "one two three" could also be deleting "wo t": of the places that give the same
 * text, it takes the start of a line, or else of a word.
 */
function findEdit(before: string, after: string): { start: number, end: number, inserted: string } {
  const start = commonStart(before, after)
  const kept = commonEnd(before.slice(start), after.slice(start))
  const end = before.length - kept
  const length = after.length - kept - start
  if (start < end && length > 0) {
    return { start, end, inserted: after.slice(start, start + length) }
  }

  // The text with the piece that was deleted or inserted
  const text = length > 0 ? after : before
  const size = Math.max(length, end - start)
  const rank = (at: number) => at === 0 || text[at - 1] === "\n" ? 2 : (hasWord(text[at - 1]!) === hasWord(text[at]!) ? 0 : 1)
  let best = start
  for (let at = start; at > 0 && text[at - 1] === text[at - 1 + size]; at--) {
    if (rank(at - 1) > rank(best) && !isInsidePair(text, at - 1)) {
      best = at - 1
    }
  }

  return { start: best, end: best + end - start, inserted: after.slice(best, best + length) }
}

// #region Comparing
/**
 * Compares two versions of a text: by line, then the changed lines by word.
 */
function compare(before: string, current: string): Region[] {
  return compareBy(lines, before, current).flatMap(region => {
    if (region.shared) {
      return [region]
    }

    const words = compareBy(tokens, before.slice(region.start, region.end), current.slice(region.newStart, region.newEnd))
    // Two different lines have spaces and commas in common too, which says nothing: only at the ends of the changed part they count without a word
    const isMeaningful = ({ shared, start, end }: Region, i: number) => shared && (i === 0 || i === words.length - 1 || hasWord(before.slice(region.start + start, region.start + end)))
    return merged(words.map((word, i) => ({
      start: region.start + word.start,
      end: region.start + word.end,
      newStart: region.newStart + word.newStart,
      newEnd: region.newStart + word.newEnd,
      shared: isMeaningful(word, i)
    })))
  })
}

function compareBy(split: (text: string) => string[], before: string, current: string): Region[] {
  const older = split(before)
  const newer = split(current)
  let first = 0
  while (first < older.length && first < newer.length && older[first] === newer[first]) {
    first++
  }

  let last = 0
  while (last < older.length - first && last < newer.length - first && older[older.length - 1 - last] === newer[newer.length - 1 - last]) {
    last++
  }

  const olderMiddle = older.slice(first, older.length - last)
  const newerMiddle = newer.slice(first, newer.length - last)
  const changes = olderMiddle.length * newerMiddle.length > MAX_PAIRS
    ? [{ buffer1: [0, olderMiddle.length] as const, buffer2: [0, newerMiddle.length] as const }]
    : diffIndices(olderMiddle, newerMiddle)

  // From numbers of pieces to offsets in the texts
  const regions: Region[] = []
  let piece = 0
  let start = 0
  let newStart = 0
  const add = (olderPieces: readonly string[], newerPieces: readonly string[], shared: boolean) => {
    const end = start + olderPieces.join("").length
    const newEnd = newStart + newerPieces.join("").length
    if (end > start || newEnd > newStart) {
      regions.push({ start, end, newStart, newEnd, shared })
    }

    start = end
    newStart = newEnd
  }

  for (const { buffer1: [at, length], buffer2: [newAt, newLength] } of changes) {
    const same = older.slice(piece, first + at)
    add(same, same, true)
    add(olderMiddle.slice(at, at + length), newerMiddle.slice(newAt, newAt + newLength), false)
    piece = first + at + length
  }

  const rest = older.slice(piece)
  add(rest, rest, true)
  return regions
}

// Changed regions next to each other become one
function merged(regions: readonly Region[]): Region[] {
  const result: Region[] = []
  for (const region of regions) {
    const last = result.at(-1)
    if (last && !last.shared && !region.shared) {
      last.end = region.end
      last.newEnd = region.newEnd
    } else {
      result.push(region)
    }
  }

  return result
}
// #endregion

// #region Offsets
/**
 * The place of an offset in the newer text.
 * @param stickTo The character it stays next to; by default the one before it, but at the start of a line the one after it.
 */
function mapOffset(before: string, current: string, regions: readonly Region[], offset: number, stickTo?: "previous" | "next"): number {
  const isLineStart = offset === 0 || before[offset - 1] === "\n"
  const next = offset < before.length && (stickTo ? stickTo === "next" : isLineStart)
  const anchor = next ? offset : offset - 1
  const region = regions.find(({ start, end }) => anchor >= start && anchor < end)
  if (!region) {
    // The older text was empty
    return 0
  }

  if (region.shared) {
    return region.newStart + offset - region.start
  }

  // Its character changed: as far from the start or the end of the changed part as before, or else after the new text, never inside it
  const older = before.slice(region.start, region.end)
  const newer = current.slice(region.newStart, region.newEnd)
  const sameStart = commonStart(older, newer)
  const sameEnd = commonEnd(older.slice(sameStart), newer.slice(sameStart))
  const at = offset - region.start
  return region.newStart + (at <= sameStart ? at : newer.length - Math.min(older.length - at, sameEnd))
}

/**
 * What deleting a range of the older text deletes from the newer one: the characters that both have. A new text that took the place of a deleted one keeps
 * the space or the line break after it, or the one before it when the range ends with it, so it doesn't run into what follows.
 */
function deletions(before: string, regions: readonly Region[], start: number, end: number): { start: number, end: number }[] {
  const isReplaced = (region: Region | undefined) => region && !region.shared && region.end > region.start && region.newEnd > region.newStart && region.start >= start && region.end <= end
  return regions.flatMap((region, i) => {
    let from = Math.max(start, region.start)
    let to = Math.min(end, region.end)
    if (!region.shared || from >= to) {
      return []
    }

    if (isReplaced(regions[i - 1])) {
      from += /^\s*/.exec(before.slice(from, to))![0].length
    }

    if (isReplaced(regions[i + 1]) && regions[i + 1]!.end === end) {
      to -= /\s*$/.exec(before.slice(from, to))![0].length
    }

    return from < to ? [{ start: region.newStart + from - region.start, end: region.newStart + to - region.start }] : []
  })
}

function commonStart(a: string, b: string): number {
  let length = 0
  while (length < a.length && length < b.length && a[length] === b[length]) {
    length++
  }

  return isInsidePair(a, length) || isInsidePair(b, length) ? length - 1 : length
}

function commonEnd(a: string, b: string): number {
  let length = 0
  while (length < a.length && length < b.length && a[a.length - 1 - length] === b[b.length - 1 - length]) {
    length++
  }

  return isInsidePair(a, a.length - length) || isInsidePair(b, b.length - length) ? length - 1 : length
}

// Between the two halves of a character outside the basic plane, such as an emoji
function isInsidePair(text: string, offset: number): boolean {
  return offset > 0 && offset < text.length && /^[\uD800-\uDBFF][\uDC00-\uDFFF]$/.test(text.slice(offset - 1, offset + 1))
}
// #endregion
