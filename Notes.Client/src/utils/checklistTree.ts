import type { ChecklistItemData } from "@/models/api.ts"

// The server's checklist limits (plan §2.4)
export const MAX_CHECKLIST_ITEMS = 2000
export const MAX_CHECKLIST_DEPTH = 8
export const MAX_ITEM_TEXT_LENGTH = 2000

/**
 * Compares two checklist trees entry by entry, including the order and every flag.
 */
export function itemsEqual(a: readonly ChecklistItemData[] | null | undefined, b: readonly ChecklistItemData[] | null | undefined): boolean {
  if (a == null || b == null) {
    return a == b
  }

  if (a.length !== b.length) {
    return false
  }

  return a.every((item, i) => {
    const other = b[i]!
    return item.id === other.id &&
      item.text === other.text &&
      item.checked === other.checked &&
      item.collapsed === other.collapsed &&
      itemsEqual(item.children, other.children)
  })
}

/**
 * The number of entries in a checklist tree, at every depth.
 */
export function countItems(items: readonly ChecklistItemData[]): number {
  let count = 0
  for (const item of items) {
    count += 1 + countItems(item.children)
  }

  return count
}

/**
 * The depth of the deepest entry; root entries are at depth 1.
 */
export function treeDepth(items: readonly ChecklistItemData[]): number {
  let depth = 0
  for (const item of items) {
    depth = Math.max(depth, 1 + treeDepth(item.children))
  }

  return depth
}

/**
 * Whether any entry, at any depth, has text other than whitespace.
 */
export function hasItemText(items: readonly ChecklistItemData[]): boolean {
  return items.some(item => item.text.trim() !== "" || hasItemText(item.children))
}

export interface FlatEntry {
  item: ChecklistItemData
  // Root entries are at depth 0
  depth: number
}

/**
 * The entries in display order (pre-order), without the descendants of collapsed entries.
 * @param limit Stop after this many entries.
 */
export function flattenVisible(items: readonly ChecklistItemData[], limit = Infinity): FlatEntry[] {
  const result: FlatEntry[] = []

  function visit(entries: readonly ChecklistItemData[], depth: number) {
    for (const item of entries) {
      if (result.length >= limit) {
        return
      }

      result.push({ item, depth })
      if (!item.collapsed) {
        visit(item.children, depth + 1)
      }
    }
  }

  visit(items, 0)
  return result
}

/**
 * The number of entries shown, without the descendants of collapsed entries.
 */
export function countVisible(items: readonly ChecklistItemData[]): number {
  let count = 0
  for (const item of items) {
    count += 1 + (item.collapsed ? 0 : countVisible(item.children))
  }

  return count
}

// #region Type conversion
const indentUnit = "  "
const checkedPrefix = "[x] "

/**
 * A checklist as text: one line per entry, two spaces per depth level, and "[x] " before checked entries. Ids and the collapsed flags are dropped.
 */
export function checklistToText(items: readonly ChecklistItemData[]): string {
  const lines: string[] = []

  function visit(entries: readonly ChecklistItemData[], depth: number) {
    for (const item of entries) {
      lines.push(indentUnit.repeat(depth) + (item.checked ? checkedPrefix : "") + item.text)
      visit(item.children, depth + 1)
    }
  }

  visit(items, 0)
  return lines.join("\n")
}

/**
 * Text as a checklist, the inverse of checklistToText: each line is an entry. A line can be at most one level deeper than the one before it and at most 8 levels deep; extra indentation stays in its text.
 * @param newId Creates the entry ids.
 * @returns null when the text doesn't fit the checklist limits.
 */
export function textToChecklist(text: string, newId: () => string): ChecklistItemData[] | null {
  if (text === "") {
    return []
  }

  const lines = text.split("\n")
  if (lines.length > MAX_CHECKLIST_ITEMS) {
    return null
  }

  const root: ChecklistItemData[] = []
  // The children list of the last entry at each depth; index 0 is the root list
  const parents: ChecklistItemData[][] = [root]

  for (const line of lines) {
    const spaces = /^ */.exec(line)![0].length
    const depth = Math.min(Math.floor(spaces / indentUnit.length), parents.length - 1, MAX_CHECKLIST_DEPTH - 1)
    let rest = line.slice(depth * indentUnit.length)
    const checked = rest.startsWith(checkedPrefix)
    if (checked) {
      rest = rest.slice(checkedPrefix.length)
    }

    if (rest.length > MAX_ITEM_TEXT_LENGTH) {
      return null
    }

    const item: ChecklistItemData = { id: newId(), text: rest, checked, collapsed: false, children: [] }
    parents[depth]!.push(item)
    parents.length = depth + 1
    parents.push(item.children)
  }

  return root
}
// #endregion
