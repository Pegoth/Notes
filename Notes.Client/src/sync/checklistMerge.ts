import type { ChecklistItemData } from "@/models/api.ts"
import { mergeText } from "@/sync/textMerge.ts"
import { countItems, MAX_CHECKLIST_DEPTH, MAX_CHECKLIST_ITEMS, MAX_ITEM_TEXT_LENGTH } from "@/utils/checklistTree.ts"
import { hasTable, mayHaveTick } from "@/utils/textFormat.ts"

type ItemFields = Pick<ChecklistItemData, "text" | "checked" | "collapsed">

interface FlatItem extends ItemFields {
  parentId: string | null
  // Position in pre-order
  index: number
}

interface FlatTree {
  // In pre-order
  items: Map<string, FlatItem>
  // Child ids by parent id (null: the root)
  children: Map<string | null, string[]>
}

interface Node {
  id: string
  parent: Node | null
  children: Node[]
}

export interface ChecklistMergeResult {
  items: ChecklistItemData[]
  // False when the merged list has more entries than the server allows
  ok: boolean
}

/**
 * Merges two versions of a checklist entry by entry. It never fails to merge, but the result can have too many entries.
 * - Fields: the local value wins if it changed relative to the base; otherwise the server's. In a text with tick boxes or a table, both sides' changes of different ones are kept.
 * - Entries added on either side are kept. An entry deleted on one side survives if the other side edited it.
 * - An entry whose parent is gone moves to its nearest surviving ancestor, at the parent's place.
 * - Order: the server's, with the entries added or moved locally re-inserted after their local previous sibling. A move that would create a cycle keeps the server's parent.
 * - Entries deeper than the depth limit move up to the deepest level, right after their ancestor there.
 */
export function mergeChecklist(baseTree: readonly ChecklistItemData[], localTree: readonly ChecklistItemData[], serverTree: readonly ChecklistItemData[]): ChecklistMergeResult {
  const base = flatten(baseTree)
  const local = flatten(localTree)
  const server = flatten(serverTree)
  const kept = keptIds(base, local, server)

  // #region Structure
  const root: Node = { id: "", parent: null, children: [] }
  const nodes = new Map<string, Node>()

  // Start from the server's structure. The surviving children of a deleted entry take its place.
  function build(ids: readonly string[], parent: Node) {
    for (const id of ids) {
      if (kept.has(id)) {
        const node: Node = { id, parent, children: [] }
        nodes.set(id, node)
        parent.children.push(node)
        build(server.children.get(id) ?? [], node)
      } else {
        build(server.children.get(id) ?? [], parent)
      }
    }
  }

  build(server.children.get(null) ?? [], root)

  // Then place the entries added or moved locally, in local pre-order, so their parents are placed first
  const moved = locallyMoved(base, local)
  for (const [id, item] of local.items) {
    if (!kept.has(id)) {
      continue
    }

    const serverItem = server.items.get(id)
    const reattached = serverItem?.parentId != null && !kept.has(serverItem.parentId)
    if (serverItem && !moved.has(id) && !reattached) {
      continue
    }

    // The local parent, or its nearest surviving ancestor
    let parent = root
    for (let parentId = item.parentId; parentId !== null; parentId = local.items.get(parentId)?.parentId ?? null) {
      const candidate = nodes.get(parentId)
      if (candidate) {
        parent = candidate
        break
      }
    }

    let node = nodes.get(id)
    if (node) {
      // The server moved the new parent under this entry: keep the server's parent
      if (isWithin(parent, node)) {
        continue
      }

      node.parent!.children.splice(node.parent!.children.indexOf(node), 1)
      node.parent = parent
    } else {
      node = { id, parent, children: [] }
      nodes.set(id, node)
    }

    insertAfterLocalPrevious(parent, node, local)
  }
  // #endregion

  // #region Fields
  function fieldsOf(id: string): ItemFields {
    const localItem = local.items.get(id)
    const serverItem = server.items.get(id)
    if (!serverItem) {
      return localItem!
    }
    if (!localItem) {
      return serverItem
    }

    const baseItem = base.items.get(id)
    return {
      text: mergeEntryText(baseItem?.text, localItem.text, serverItem.text),
      checked: pick(baseItem?.checked, localItem.checked, serverItem.checked),
      collapsed: pick(baseItem?.collapsed, localItem.collapsed, serverItem.collapsed)
    }
  }

  function toItem(node: Node, children: ChecklistItemData[]): ChecklistItemData {
    const { text, checked, collapsed } = fieldsOf(node.id)
    return { id: node.id, text, checked, collapsed, children }
  }

  function output(children: readonly Node[], depth: number): ChecklistItemData[] {
    const result: ChecklistItemData[] = []
    for (const child of children) {
      if (depth < MAX_CHECKLIST_DEPTH) {
        result.push(toItem(child, output(child.children, depth + 1)))
      } else {
        // Too deep: the descendants become siblings after this entry
        result.push(toItem(child, []), ...descendants(child).map(descendant => toItem(descendant, [])))
      }
    }

    return result
  }
  // #endregion

  const items = output(root.children, 1)
  return { items, ok: countItems(items) <= MAX_CHECKLIST_ITEMS }
}

// #region Helpers
function flatten(tree: readonly ChecklistItemData[]): FlatTree {
  const items = new Map<string, FlatItem>()
  const children = new Map<string | null, string[]>()

  function walk(list: readonly ChecklistItemData[], parentId: string | null) {
    const ids: string[] = []
    for (const item of list) {
      // Ids are unique within a note; skip a duplicate rather than corrupt the tree
      if (items.has(item.id)) {
        continue
      }

      ids.push(item.id)
      items.set(item.id, { parentId, index: items.size, text: item.text, checked: item.checked, collapsed: item.collapsed })
      walk(item.children, item.id)
    }

    children.set(parentId, ids)
  }

  walk(tree, null)
  return { items, children }
}

function contentChanged(base: ItemFields, other: ItemFields) {
  return base.text !== other.text || base.checked !== other.checked || base.collapsed !== other.collapsed
}

// The local value wins if it changed relative to the base
function pick<T>(base: T | undefined, local: T, server: T): T {
  return base !== undefined && local === base ? server : local
}

// As pick, but tick boxes and tables keep the changes of both sides where they can
function mergeEntryText(base: string | undefined, local: string, server: string): string {
  if (base !== undefined && local !== base && server !== base && local !== server && (mayHaveTick(base) || hasTable(base))) {
    const merged = mergeText(base, local, server)
    if (merged !== undefined && merged.length <= MAX_ITEM_TEXT_LENGTH) {
      return merged
    }
  }

  return pick(base, local, server)
}

/**
 * The entries in the result: those on both sides, those added on either side, and those deleted on one side but edited on the other (edit beats delete).
 */
function keptIds(base: FlatTree, local: FlatTree, server: FlatTree) {
  const kept = new Set<string>()
  for (const [id, item] of local.items) {
    const baseItem = base.items.get(id)
    if (server.items.has(id) || !baseItem || contentChanged(baseItem, item)) {
      kept.add(id)
    }
  }

  for (const [id, item] of server.items) {
    const baseItem = base.items.get(id)
    if (!local.items.has(id) && (!baseItem || contentChanged(baseItem, item))) {
      kept.add(id)
    }
  }

  return kept
}

/**
 * The entries moved locally: those with a new parent, and those outside the longest run of siblings that kept their base order. Entries added or deleted next to an entry don't count as moving it.
 */
function locallyMoved(base: FlatTree, local: FlatTree) {
  const moved = new Set<string>()
  for (const [parentId, ids] of local.children) {
    const stayed: string[] = []
    for (const id of ids) {
      const baseItem = base.items.get(id)
      if (!baseItem) {
        continue
      }

      if (baseItem.parentId === parentId) {
        stayed.push(id)
      } else {
        moved.add(id)
      }
    }

    const inOrder = longestIncreasing(stayed, id => base.items.get(id)!.index)
    for (const id of stayed) {
      if (!inOrder.has(id)) {
        moved.add(id)
      }
    }
  }

  return moved
}

/**
 * The longest subsequence whose keys increase (patience sorting).
 */
function longestIncreasing(ids: readonly string[], key: (id: string) => number) {
  const keys = ids.map(id => key(id))
  // tails[n]: the position of the smallest last element of an increasing run of length n + 1
  const tails: number[] = []
  const previous: number[] = []

  for (const [i, k] of keys.entries()) {
    let low = 0
    let high = tails.length
    while (low < high) {
      const middle = (low + high) >> 1
      if (keys[tails[middle]!]! < k) {
        low = middle + 1
      } else {
        high = middle
      }
    }

    previous[i] = low > 0 ? tails[low - 1]! : -1
    tails[low] = i
  }

  const result = new Set<string>()
  for (let i = tails.at(-1) ?? -1; i >= 0; i = previous[i]!) {
    result.add(ids[i]!)
  }

  return result
}

function isWithin(node: Node, ancestor: Node) {
  for (let current: Node | null = node; current; current = current.parent) {
    if (current === ancestor) {
      return true
    }
  }

  return false
}

/**
 * Inserts the node after the sibling that comes closest before it in local pre-order; first if there is none. Entries the local side doesn't have are skipped.
 */
function insertAfterLocalPrevious(parent: Node, node: Node, local: FlatTree) {
  const order = local.items.get(node.id)!.index
  let at = 0
  let best = -1
  for (const [i, child] of parent.children.entries()) {
    const index = local.items.get(child.id)?.index
    if (index !== undefined && index < order && index > best) {
      best = index
      at = i + 1
    }
  }

  parent.children.splice(at, 0, node)
}

function descendants(node: Node): Node[] {
  return node.children.flatMap(child => [child, ...descendants(child)])
}
// #endregion
