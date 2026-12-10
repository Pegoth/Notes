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
