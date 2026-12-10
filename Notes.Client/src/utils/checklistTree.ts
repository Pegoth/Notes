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
 * @param hideChildrenOf Also leave out the descendants of this entry (the one being dragged).
 */
export function flattenVisible(items: readonly ChecklistItemData[], limit = Infinity, hideChildrenOf?: string): FlatEntry[] {
  const result: FlatEntry[] = []

  function visit(entries: readonly ChecklistItemData[], depth: number) {
    for (const item of entries) {
      if (result.length >= limit) {
        return
      }

      result.push({ item, depth })
      if (!item.collapsed && item.id !== hideChildrenOf) {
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

// #region Editing
// Each operation returns a new tree and leaves the given one untouched: the entries on the changed path are copied, the rest is shared.
// An operation on an id that isn't in the tree returns an unchanged copy.

/**
 * A new empty entry.
 */
export function newItem(id: string): ChecklistItemData {
  return { id, text: "", checked: false, collapsed: false, children: [] }
}

export function findItem(items: readonly ChecklistItemData[], id: string): ChecklistItemData | undefined {
  for (const item of items) {
    if (item.id === id) {
      return item
    }

    const found = findItem(item.children, id)
    if (found) {
      return found
    }
  }

  return undefined
}

// Replaces the entry with the id by what `change` returns; undefined when the id isn't in the tree
function mapItem(items: readonly ChecklistItemData[], id: string, change: (item: ChecklistItemData) => ChecklistItemData): ChecklistItemData[] | undefined {
  for (const [index, item] of items.entries()) {
    if (item.id === id) {
      return items.with(index, change(item))
    }

    const children = mapItem(item.children, id, change)
    if (children) {
      return items.with(index, { ...item, children })
    }
  }

  return undefined
}

export function setItemText(items: readonly ChecklistItemData[], id: string, text: string): ChecklistItemData[] {
  return mapItem(items, id, item => ({ ...item, text })) ?? [...items]
}

function withChecked(item: ChecklistItemData, checked: boolean): ChecklistItemData {
  return { ...item, checked, children: item.children.map(child => withChecked(child, checked)) }
}

/**
 * Ticks or unticks an entry together with all its descendants. Its ancestors don't change.
 */
export function toggleItemChecked(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] {
  return mapItem(items, id, item => withChecked(item, !item.checked)) ?? [...items]
}

export function toggleItemCollapsed(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] {
  return mapItem(items, id, item => ({ ...item, collapsed: !item.collapsed })) ?? [...items]
}

/**
 * Inserts an entry as the next sibling of another, so it comes after that entry's whole subtree.
 * @param afterId The entry to insert after; null appends to the root.
 */
export function insertItemAfter(items: readonly ChecklistItemData[], afterId: string | null, newEntry: ChecklistItemData): ChecklistItemData[] {
  if (afterId === null) {
    return [...items, newEntry]
  }

  function insert(entries: readonly ChecklistItemData[]): ChecklistItemData[] | undefined {
    const index = entries.findIndex(item => item.id === afterId)
    if (index !== -1) {
      return entries.toSpliced(index + 1, 0, newEntry)
    }

    for (const [i, item] of entries.entries()) {
      const children = insert(item.children)
      if (children) {
        return entries.with(i, { ...item, children })
      }
    }

    return undefined
  }

  return insert(items) ?? [...items]
}

// Takes the entry out of the tree; with keepChildren, its children take its place
function without(items: readonly ChecklistItemData[], id: string, keepChildren: boolean): ChecklistItemData[] | undefined {
  const index = items.findIndex(item => item.id === id)
  if (index !== -1) {
    return items.toSpliced(index, 1, ...(keepChildren ? items[index]!.children : []))
  }

  for (const [i, item] of items.entries()) {
    const children = without(item.children, id, keepChildren)
    if (children) {
      return items.with(i, { ...item, children })
    }
  }

  return undefined
}

/**
 * Removes an entry. Its children move up into its place.
 */
export function removeItem(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] {
  return without(items, id, true) ?? [...items]
}

/**
 * Where a dragged entry goes: under `parentId` (null: the root), right after its child `afterId` (null: as the first child).
 */
export interface DropPosition {
  parentId: string | null
  afterId: string | null
}

/**
 * Moves an entry with its subtree. A collapsed new parent is expanded, so the entry stays in sight.
 * @returns An unchanged copy when the position is inside the entry's own subtree, names an entry that isn't there, or would make the tree too deep.
 */
export function moveItem(items: readonly ChecklistItemData[], id: string, position: DropPosition): ChecklistItemData[] {
  const { parentId, afterId } = position
  const entry = findItem(items, id)
  if (!entry || parentId === id || afterId === id || (parentId !== null && findItem(entry.children, parentId))) {
    return [...items]
  }

  const rest = without(items, id, false)!

  // undefined when afterId isn't one of the siblings
  function insertInto(siblings: readonly ChecklistItemData[]): ChecklistItemData[] | undefined {
    const index = afterId === null ? 0 : siblings.findIndex(item => item.id === afterId) + 1
    return index === 0 && afterId !== null ? undefined : siblings.toSpliced(index, 0, entry!)
  }

  let result: ChecklistItemData[] | undefined
  if (parentId === null) {
    result = insertInto(rest)
  } else {
    let placed = false
    result = mapItem(rest, parentId, parent => {
      const children = insertInto(parent.children)
      placed = children !== undefined
      return children ? { ...parent, collapsed: false, children } : parent
    })
    if (!placed) {
      result = undefined
    }
  }

  return result && treeDepth(result) <= MAX_CHECKLIST_DEPTH ? result : [...items]
}

/**
 * Projects a drag onto the rows shown: the depth the entry would get and where it would go.
 * @param rows The rows shown, without the dragged entry and its descendants.
 * @param gap The entry goes before rows[gap]; rows.length is the end.
 * @param depth The depth the pointer asks for; it is clamped so that the next row keeps its parent, the entry is at most one level deeper than the previous row, and its subtree stays within the depth limit.
 * @param subtreeDepth The depth of the dragged subtree; 1 for an entry without children.
 * @returns undefined when the subtree can't fit there.
 */
export function projectDrop(rows: readonly FlatEntry[], gap: number, depth: number, subtreeDepth: number): (DropPosition & { depth: number }) | undefined {
  const previous = rows[gap - 1]
  const next = rows[gap]
  const min = next?.depth ?? 0
  const max = Math.min(previous ? previous.depth + 1 : 0, MAX_CHECKLIST_DEPTH - subtreeDepth)
  if (min > max) {
    return undefined
  }

  const target = Math.min(Math.max(depth, min), max)
  let parentId: string | null = null
  let afterId: string | null = null
  // Going back from the gap, the first row at the target depth is the previous sibling and the first shallower one is the parent
  for (let i = gap - 1; i >= 0; i--) {
    const row = rows[i]!
    if (row.depth < target) {
      parentId = row.item.id
      break
    }

    if (row.depth === target && afterId === null) {
      afterId = row.item.id
    }
  }

  return { depth: target, parentId, afterId }
}
// #endregion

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
