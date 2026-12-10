import { generateKeyBetween } from "fractional-indexing"

// What the server accepts as a sort key (plan §2.7)
const keyPattern = /^[0-9A-Z]{1,256}$/i

/**
 * Compares two strings by UTF-16 code units, like the server's StringComparer.Ordinal. Never use localeCompare for keys or ids.
 */
export function compareOrdinal(a: string, b: string): number {
  if (a < b) {
    return -1
  }
  return a > b ? 1 : 0
}

/**
 * The display order of notes: by sort key, then by id.
 */
export function compareByKey(a: { sortKey: string, id: string }, b: { sortKey: string, id: string }): number {
  return compareOrdinal(a.sortKey, b.sortKey) || compareOrdinal(a.id, b.id)
}

/**
 * Whether the key is one fractional-indexing can generate keys next to. The server accepts any base62 key, so another client could store one that isn't.
 */
export function isValidKey(key: string): boolean {
  if (!keyPattern.test(key)) {
    return false
  }

  try {
    generateKeyBetween(key, null)
    return true
  } catch {
    return false
  }
}

/**
 * A key that sorts after `lower` (null: the start) and before the first usable key of `candidates`. The candidates are the keys that follow, in order: a key that is invalid or doesn't sort after `lower` is skipped, and null (or the end of the list) stands for the end.
 */
function keyAfter(lower: string | null, candidates: Iterable<string | null | undefined>): string {
  let upper: string | null = null
  for (const key of candidates) {
    if (key == null) {
      break
    }

    if (isValidKey(key) && (lower === null || key > lower)) {
      upper = key
      break
    }
  }

  try {
    return generateKeyBetween(lower, upper)
  } catch {
    // Only at the very ends of the key space
    return generateKeyBetween(lower, null)
  }
}

/**
 * A key between `prev` and `next`, the neighbours in the displayed list (null or undefined: the start or the end). It never throws.
 * - An invalid `prev` counts as the start. repairTies replaces invalid keys after each pull, so this is only a fallback.
 * - When `next` is equal to `prev` (a tie that wasn't repaired yet), invalid or out of order, it skips on to the first key of `following` (the keys after `next`) that sorts after `prev`.
 */
export function keyBetween(prev: string | null | undefined, next: string | null | undefined, following: readonly string[] = []): string {
  const lower = prev != null && isValidKey(prev) ? prev : null
  return keyAfter(lower, [next, ...following])
}

/**
 * Finds the notes to re-key so that every key is valid and distinct, without changing the displayed order.
 * In each run of equal keys the smallest id keeps the key and the others get keys between it and the next distinct key, in id order. Devices with the same data make the same changes, so they converge.
 * @returns The new key of each changed note, by id.
 */
export function repairTies(items: readonly { id: string, sortKey: string }[]): Map<string, string> {
  const sorted = items.toSorted(compareByKey)
  const changes = new Map<string, string>()
  let prev: string | null = null

  for (const [i, item] of sorted.entries()) {
    if (isValidKey(item.sortKey) && (prev === null || item.sortKey > prev)) {
      prev = item.sortKey
      continue
    }

    const key = keyAfter(prev, sorted.slice(i + 1).map(next => next.sortKey))
    changes.set(item.id, key)
    prev = key
  }

  return changes
}

/**
 * The new key of a note dropped at `index` of the displayed list (already in its new order). The displayed list can be a filtered view (a group page) of `all`, every live note in display order.
 * The note goes right after its new previous neighbour in the global order, or right before its new next neighbour when it is first. So it lands between its displayed neighbours without tying with a note outside the view.
 * @returns undefined when no other note is displayed.
 */
export function keyForDrop(displayed: readonly { id: string, sortKey: string }[], all: readonly { id: string, sortKey: string }[], index: number): string | undefined {
  const moved = displayed[index]
  if (!moved) {
    return undefined
  }

  const others = all.filter(note => note.id !== moved.id)
  const prev = displayed[index - 1]
  const next = displayed[index + 1]
  const prevAt = prev ? others.findIndex(note => note.id === prev.id) : -1
  const nextAt = next ? others.findIndex(note => note.id === next.id) : -1

  if (prev && prevAt !== -1) {
    return keyBetween(prev.sortKey, others[prevAt + 1]?.sortKey, others.slice(prevAt + 2).map(note => note.sortKey))
  }

  if (next && nextAt !== -1) {
    return keyBetween(others[nextAt - 1]?.sortKey, next.sortKey, others.slice(nextAt + 1).map(note => note.sortKey))
  }

  // The neighbours aren't in the global list (it is out of date): use the displayed ones
  return prev || next ? keyBetween(prev?.sortKey, next?.sortKey, displayed.slice(index + 2).map(note => note.sortKey)) : undefined
}
