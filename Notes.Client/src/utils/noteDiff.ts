import type { ChecklistItemData, NoteType } from "@/models/api.ts"
import { diffComm } from "node-diff3"

/**
 * What of a note is compared line by line.
 */
export interface NoteSnapshot {
  type: NoteType
  title: string
  text?: string | null
  items?: ChecklistItemData[] | null
}

export type DiffKind = "same" | "added" | "removed"

/**
 * A run of words that stayed, came or went.
 */
export interface Segment {
  kind: DiffKind
  text: string
}

/**
 * A line of a text note: unchanged, added, removed, or changed in place (with its words marked).
 */
export interface TextLine {
  kind: DiffKind | "changed"
  text: string
  segments?: Segment[]
}

/**
 * An entry of a checklist, in the newer version's order, with the removed entries where they were.
 */
export interface ChecklistRow {
  kind: DiffKind | "changed"
  id: string
  depth: number
  checked: boolean
  text: string
  // Set when the text changed
  segments?: Segment[]
  // Set when only the tick changed, or the tick changed too
  tick?: "ticked" | "unticked"
  // It has another parent or another place among the entries both versions have
  moved?: boolean
}

export type DiffPart = { type: "Text", lines: TextLine[] } | { type: "Checklist", rows: ChecklistRow[] }

export interface NoteDiff {
  // The title's words; all "same" when it didn't change
  title: Segment[]
  // One part, or two when the type changed: the older content removed, the newer added
  parts: DiffPart[]
}

/**
 * A run of unchanged rows left out of a diff, which can be shown on request.
 */
export interface Gap<T> {
  kind: "gap"
  rows: T[]
}

// #region Words and lines
/**
 * The pieces of a text that are compared: its words, and the spaces and each punctuation mark between them.
 */
export function tokens(text: string): string[] {
  return text.match(/[\p{L}\p{N}_]+|\s+|[^\p{L}\p{N}_\s]/gu) ?? []
}

/**
 * Compares two strings word by word: words, spaces and each punctuation mark are compared apart.
 */
export function diffWords(before: string, after: string): Segment[] {
  const segments: Segment[] = []
  const add = (kind: DiffKind, words: readonly string[]) => {
    const text = words.join("")
    if (text === "") {
      return
    }

    const last = segments.at(-1)
    if (last?.kind === kind) {
      last.text += text
    } else {
      segments.push({ kind, text })
    }
  }

  for (const chunk of diffComm(tokens(before), tokens(after))) {
    if (chunk.common) {
      add("same", chunk.common)
    } else {
      add("removed", chunk.buffer1)
      add("added", chunk.buffer2)
    }
  }

  return segments
}

function lines(text: string | null | undefined): string[] {
  return text ? text.split("\n") : []
}

/**
 * Compares two texts line by line. A line replaced by one line is shown as changed in place when the two share a word; otherwise the old lines are
 * removed and the new ones added.
 */
export function diffLines(before: string | null | undefined, after: string | null | undefined): TextLine[] {
  const result: TextLine[] = []
  for (const chunk of diffComm(lines(before), lines(after))) {
    if (chunk.common) {
      result.push(...chunk.common.map(text => ({ kind: "same" as const, text })))
      continue
    }

    const { buffer1: removed, buffer2: added } = chunk
    if (removed.length === added.length) {
      const paired = removed.map((text, i) => ({ before: text, after: added[i]!, segments: diffWords(text, added[i]!) }))
      if (paired.every(pair => pair.segments.some(segment => segment.kind === "same" && segment.text.trim() !== ""))) {
        result.push(...paired.map(pair => ({ kind: "changed" as const, text: pair.after, segments: pair.segments })))
        continue
      }
    }

    result.push(...removed.map(text => ({ kind: "removed" as const, text })), ...added.map(text => ({ kind: "added" as const, text })))
  }

  return result
}

/**
 * Leaves out runs of unchanged rows, keeping `context` rows next to each change. A diff without changes is left out whole.
 */
export function foldUnchanged<T extends { kind: string }>(rows: readonly T[], context = 1): (T | Gap<T>)[] {
  const changed = rows.map(row => row.kind !== "same")
  const keep = rows.map((_, i) => changed.slice(Math.max(0, i - context), i + context + 1).includes(true))
  const result: (T | Gap<T>)[] = []
  let gap: T[] = []
  for (const [i, row] of rows.entries()) {
    if (keep[i]) {
      if (gap.length > 0) {
        result.push({ kind: "gap", rows: gap })
        gap = []
      }

      result.push(row)
    } else {
      gap.push(row)
    }
  }

  if (gap.length > 0) {
    result.push({ kind: "gap", rows: gap })
  }

  return result
}
// #endregion

// #region Checklists
interface FlatItem {
  item: ChecklistItemData
  depth: number
  parentId: string | null
}

function flatten(items: readonly ChecklistItemData[] | null | undefined): FlatItem[] {
  const result: FlatItem[] = []
  const visit = (entries: readonly ChecklistItemData[], depth: number, parentId: string | null) => {
    for (const item of entries) {
      result.push({ item, depth, parentId })
      visit(item.children, depth + 1, item.id)
    }
  }

  visit(items ?? [], 0, null)
  return result
}

/**
 * Compares two checklists entry by entry (by id). Collapsing isn't a change. Entries that are in both but in another order count as moved,
 * except those the longest common order keeps in place.
 */
export function diffChecklist(before: readonly ChecklistItemData[] | null | undefined, after: readonly ChecklistItemData[] | null | undefined): ChecklistRow[] {
  const older = flatten(before)
  const newer = flatten(after)
  const olderById = new Map(older.map(entry => [entry.item.id, entry]))
  const newerIds = new Set(newer.map(entry => entry.item.id))

  // The common entries outside the longest common order were moved
  const moved = new Set<string>()
  for (const chunk of diffComm(older.map(entry => entry.item.id).filter(id => newerIds.has(id)), newer.map(entry => entry.item.id).filter(id => olderById.has(id)))) {
    if (!chunk.common) {
      for (const id of chunk.buffer2) {
        moved.add(id)
      }
    }
  }

  // A removed entry goes after the last entry before it that is still there
  const removedAfter = new Map<string | null, FlatItem[]>()
  let previous: string | null = null
  for (const entry of older) {
    if (newerIds.has(entry.item.id)) {
      previous = entry.item.id
    } else {
      removedAfter.set(previous, [...removedAfter.get(previous) ?? [], entry])
    }
  }

  const rows: ChecklistRow[] = []
  const addRemoved = (key: string | null) => {
    for (const { item, depth } of removedAfter.get(key) ?? []) {
      rows.push({ kind: "removed", id: item.id, depth, checked: item.checked, text: item.text })
    }
  }

  addRemoved(null)
  for (const { item, depth, parentId } of newer) {
    const old = olderById.get(item.id)
    if (old) {
      const textChanged = old.item.text !== item.text
      const tick = old.item.checked === item.checked ? undefined : (item.checked ? "ticked" as const : "unticked" as const)
      const wasMoved = old.parentId !== parentId || moved.has(item.id)
      rows.push({
        kind: textChanged || tick || wasMoved ? "changed" : "same",
        id: item.id,
        depth,
        checked: item.checked,
        text: item.text,
        ...textChanged && { segments: diffWords(old.item.text, item.text) },
        ...tick && { tick },
        ...wasMoved && { moved: true }
      })
    } else {
      rows.push({ kind: "added", id: item.id, depth, checked: item.checked, text: item.text })
    }

    addRemoved(item.id)
  }

  return rows
}
// #endregion

function part(content: NoteSnapshot, older: NoteSnapshot | null, newer: NoteSnapshot | null): DiffPart {
  return content.type === "Text"
    ? { type: "Text", lines: diffLines(older?.text, newer?.text) }
    : { type: "Checklist", rows: diffChecklist(older?.items, newer?.items) }
}

/**
 * Compares two versions of a note. Null on one side: the note was created (all added) or deleted (all removed).
 * A created note's title stays plain, a deleted note's title is removed too.
 */
export function diffNote(before: NoteSnapshot | null, after: NoteSnapshot | null): NoteDiff {
  const title = diffWords(before?.title ?? after?.title ?? "", after ? after.title : "")
  if (before && after && before.type !== after.type) {
    return { title, parts: [part(before, before, null), part(after, null, after)] }
  }

  const content = after ?? before
  return { title, parts: content ? [part(content, before, after)] : [] }
}

/**
 * Whether two versions have the same body: the same type, and the same text or entries. Which entries are collapsed doesn't count.
 */
export function bodyEqual(a: Omit<NoteSnapshot, "title">, b: Omit<NoteSnapshot, "title">): boolean {
  if (a.type !== b.type || (a.text ?? null) !== (b.text ?? null)) {
    return false
  }

  return entriesEqual(a.items ?? [], b.items ?? [])
}

function entriesEqual(a: readonly ChecklistItemData[], b: readonly ChecklistItemData[]): boolean {
  return a.length === b.length && a.every((item, i) => {
    const other = b[i]!
    return item.id === other.id && item.text === other.text && item.checked === other.checked && entriesEqual(item.children, other.children)
  })
}
