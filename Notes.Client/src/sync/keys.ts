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
