import type { ChecklistItemData } from "@/models/api.ts"
import { findFormatPairs, findTables, type FormatPair, isSeparatorLine, isSliderOnly, isValuePair, type TablePlace } from "@/utils/textFormat.ts"

// The server's checklist limits
export const MAX_CHECKLIST_ITEMS = 2000
export const MAX_CHECKLIST_DEPTH = 8
export const MAX_ITEM_TEXT_LENGTH = 2000

/**
 * Compares two checklist trees entry by entry, including the order and every flag.
 * @param ignoreCollapsed Which entries are collapsed doesn't matter.
 */
export function itemsEqual(a: readonly ChecklistItemData[] | null | undefined, b: readonly ChecklistItemData[] | null | undefined, ignoreCollapsed = false): boolean {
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
      (ignoreCollapsed || item.collapsed === other.collapsed) &&
      itemsEqual(item.children, other.children, ignoreCollapsed)
  })
}

/**
 * The tree `items`, made of the objects of `previous` wherever an entry and everything below it is the same. Shown in place of `previous`, it draws only the
 * changed entries again.
 */
export function reuseItems(previous: readonly ChecklistItemData[], items: readonly ChecklistItemData[]): ChecklistItemData[] {
  const known = new Map<string, ChecklistItemData>()
  function collect(list: readonly ChecklistItemData[]) {
    for (const item of list) {
      known.set(item.id, item)
      collect(item.children)
    }
  }

  function reuse(list: readonly ChecklistItemData[]): ChecklistItemData[] {
    return list.map(item => {
      const children = reuse(item.children)
      const old = known.get(item.id)
      const isSame = old &&
        old.text === item.text &&
        old.checked === item.checked &&
        old.collapsed === item.collapsed &&
        old.children.length === children.length &&
        children.every((child, i) => child === old.children[i])
      return isSame ? old : { ...item, children }
    })
  }

  collect(previous)
  return reuse(items)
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

// Inserts an entry as the sibling right before (offset 0) or after (offset 1) another; undefined when the id isn't in the tree
function insertBeside(items: readonly ChecklistItemData[], id: string, newEntry: ChecklistItemData, offset: 0 | 1): ChecklistItemData[] | undefined {
  const index = items.findIndex(item => item.id === id)
  if (index !== -1) {
    return items.toSpliced(index + offset, 0, newEntry)
  }

  for (const [i, item] of items.entries()) {
    const children = insertBeside(item.children, id, newEntry, offset)
    if (children) {
      return items.with(i, { ...item, children })
    }
  }

  return undefined
}

/**
 * Inserts an entry as the next sibling of another, so it comes after that entry's whole subtree.
 * @param afterId The entry to insert after; null appends to the root.
 */
export function insertItemAfter(items: readonly ChecklistItemData[], afterId: string | null, newEntry: ChecklistItemData): ChecklistItemData[] {
  return afterId === null ? [...items, newEntry] : insertBeside(items, afterId, newEntry, 1) ?? [...items]
}

/**
 * Splits an entry at the caret, as Enter does: the entry keeps the text before the selection, and the text after it moves to a new, unchecked entry.
 * The new entry is the next sibling, after the entry's whole subtree, so the children stay with the first part.
 * At the very start of an entry with text, the new empty entry goes before it instead, so the text keeps its place and its children.
 * @param text The entry's text as the editor holds it.
 * @param start The selection's start; the selected text is dropped.
 * @param end The selection's end.
 * @returns The new tree, and the entry that takes the caret (at its start).
 */
export function splitItem(items: readonly ChecklistItemData[], id: string, text: string, start: number, end: number, newId: string): { items: ChecklistItemData[], focusId: string } {
  const entry = newItem(newId)
  if (start === 0 && end === 0 && text !== "") {
    return { items: insertBeside(items, id, entry, 0) ?? [...items], focusId: id }
  }

  const head = mapItem(items, id, item => ({ ...item, text: text.slice(0, start) }))
  return head ? { items: insertBeside(head, id, { ...entry, text: text.slice(end) }, 1)!, focusId: newId } : { items: [...items], focusId: id }
}

// Takes the entry with its subtree out of the tree; undefined when the id isn't in the tree
function without(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] | undefined {
  const index = items.findIndex(item => item.id === id)
  if (index !== -1) {
    return items.toSpliced(index, 1)
  }

  for (const [i, item] of items.entries()) {
    const children = without(item.children, id)
    if (children) {
      return items.with(i, { ...item, children })
    }
  }

  return undefined
}

/**
 * Removes an entry with all its descendants.
 */
export function removeItem(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] {
  return without(items, id) ?? [...items]
}

/**
 * Merges an entry into the row shown before it, as Backspace at its start does: its text is appended to that entry's text, and the entry is removed.
 * The other entry keeps its checked state, collapse flag and children.
 * @param intoId The row before the entry: its parent, or the last shown entry of the previous sibling's subtree.
 * @param text The entry's text as the editor holds it.
 * @returns undefined, and nothing to do, when the entry has children, the joined text would be longer than MAX_ITEM_TEXT_LENGTH, or either id isn't in the tree.
 */
export function mergeItem(items: readonly ChecklistItemData[], id: string, intoId: string, text: string): ChecklistItemData[] | undefined {
  const entry = findItem(items, id)
  const into = findItem(items, intoId)
  if (!entry || !into || entry === into || entry.children.length > 0 || into.text.length + text.length > MAX_ITEM_TEXT_LENGTH) {
    return undefined
  }

  return without(mapItem(items, intoId, item => ({ ...item, text: item.text + text }))!, id)
}

interface Place {
  // The entry's parent; null at the root
  parentId: string | null
  siblings: readonly ChecklistItemData[]
  index: number
}

// Where the entry with the id is; undefined when it isn't in the tree
function locate(items: readonly ChecklistItemData[], id: string, parentId: string | null = null): Place | undefined {
  const index = items.findIndex(item => item.id === id)
  if (index !== -1) {
    return { parentId, siblings: items, index }
  }

  for (const item of items) {
    const place = locate(item.children, id, item.id)
    if (place) {
      return place
    }
  }

  return undefined
}

// The tree with the children of `parentId` (null: the root entries) replaced
function withSiblings(items: readonly ChecklistItemData[], parentId: string | null, siblings: ChecklistItemData[]): ChecklistItemData[] {
  return parentId === null ? siblings : mapItem(items, parentId, parent => ({ ...parent, children: siblings }))!
}

/**
 * Indents an entry, as Tab does: it becomes the last child of its previous sibling, which is expanded so the entry stays in sight.
 * @returns undefined, and nothing to do, when the entry is the first of its siblings, the tree would get too deep, or the id isn't in the tree.
 */
export function indentItem(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] | undefined {
  const place = locate(items, id)
  if (!place || place.index === 0) {
    return undefined
  }

  const { parentId, siblings, index } = place
  const previous = siblings[index - 1]!
  const parent = { ...previous, collapsed: false, children: [...previous.children, siblings[index]!] }
  const result = withSiblings(items, parentId, siblings.toSpliced(index - 1, 2, parent))
  return treeDepth(result) <= MAX_CHECKLIST_DEPTH ? result : undefined
}

/**
 * Unindents an entry, as Shift+Tab does: it becomes the next sibling of its parent, and the siblings that came after it become its last children, so no row
 * moves on screen. It is expanded when it gets children that way.
 * @returns undefined, and nothing to do, when the entry is at the root or the id isn't in the tree.
 */
export function outdentItem(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] | undefined {
  const place = locate(items, id)
  const parentPlace = place?.parentId ? locate(items, place.parentId) : undefined
  if (!place || !parentPlace) {
    return undefined
  }

  const { siblings, index } = place
  const entry = siblings[index]!
  const following = siblings.slice(index + 1)
  const moved = following.length > 0 ? { ...entry, collapsed: false, children: [...entry.children, ...following] } : entry
  const parent = { ...parentPlace.siblings[parentPlace.index]!, children: siblings.slice(0, index) }
  return withSiblings(items, parentPlace.parentId, parentPlace.siblings.toSpliced(parentPlace.index, 1, parent, moved))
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

  const rest = without(items, id)!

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

// A separator and a slider are shown without a checkbox, whatever their entry says
function isTickable(item: ChecklistItemData): boolean {
  return !isSeparatorLine(item.text) && !isSliderOnly(item.text)
}

/**
 * Moves an entry that was just ticked or unticked, with its subtree, to its place among its siblings: a ticked one to the end, and an unticked one from the
 * ticked entries at the end to right above them.
 * @param toSeparator The end is the next separator after the entry, if there is one, instead of the end of the siblings.
 * @returns undefined, and nothing to do, when the entry is in its place, has no checkbox, or isn't in the tree. An unticked entry with other unticked ones after
 * it is in its place.
 */
export function placeTicked(items: readonly ChecklistItemData[], id: string, toSeparator: boolean): ChecklistItemData[] | undefined {
  const place = locate(items, id)
  const entry = place?.siblings[place.index]
  if (!place || !entry || !isTickable(entry)) {
    return undefined
  }

  const { parentId, siblings, index } = place
  const rest = siblings.toSpliced(index, 1)
  const separator = toSeparator ? rest.findIndex((item, i) => i >= index && isSeparatorLine(item.text)) : -1
  let target = separator === -1 ? rest.length : separator
  if (!entry.checked) {
    while (target > 0 && rest[target - 1]!.checked && isTickable(rest[target - 1]!)) {
      target--
    }

    if (target > index) {
      return undefined
    }
  }

  return target === index ? undefined : withSiblings(items, parentId, rest.toSpliced(target, 0, entry))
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
const uncheckedPrefix = "[ ] "
// The further lines of an entry start this far past the entry's indentation, under the text after its marker
const continuationIndent = " ".repeat(checkedPrefix.length)

// Whether a line starting there is inside code: after an opening code tag, up to the line of its closing tag
function isCodeLine(codes: readonly FormatPair[], lineStart: number) {
  return codes.some(code => code.open.end <= lineStart && lineStart <= code.close.start)
}

function findCodes(text: string) {
  return findFormatPairs(text).filter(pair => pair.command === "code")
}

// Whether a line starting there is in a table: after the line of its opening tag, up to the one of its closing tag
function isTableLine(tables: readonly TablePlace[], lineStart: number) {
  return tables.some(table => table.start < lineStart && lineStart <= table.end)
}

/**
 * A checklist as text: one line per entry, two spaces per depth level and a "[ ] " or "[x] " marker. The further lines of a multi-line entry are indented to line up under its text,
 * except lines inside code, which stay as typed. A table's tags must be alone on their lines, so an entry that starts with a table has only its marker on the first line.
 * Ids and the collapsed flags are dropped.
 */
export function checklistToText(items: readonly ChecklistItemData[]): string {
  const lines: string[] = []

  function visit(entries: readonly ChecklistItemData[], depth: number) {
    const indent = indentUnit.repeat(depth)
    for (const item of entries) {
      const entryLines = item.text.split("\n")
      const first = findTables(item.text)[0]?.start === 0 ? undefined : entryLines.shift()!
      const codes = findCodes(item.text)
      let lineStart = first === undefined ? 0 : first.length + 1
      lines.push(
        indent + (item.checked ? checkedPrefix : uncheckedPrefix) + (first ?? ""),
        // Empty lines are padded too, so they read back as part of the entry
        ...entryLines.map(line => {
          const inCode = isCodeLine(codes, lineStart)
          lineStart += line.length + 1
          return inCode ? line : indent + continuationIndent + line
        })
      )
      visit(item.children, depth + 1)
    }
  }

  visit(items, 0)
  return lines.join("\n")
}

/**
 * Text as a checklist, the inverse of checklistToText.
 * - A line indented at least 4 spaces past the entry before it continues that entry's text, and so does a line inside code, as typed, or in a table: they stay in one entry.
 * - Every other line is an entry. It can be at most one level deeper than the entry before it and at most 8 levels deep; extra indentation stays in its text. A "[x] " or "[ ] " marker sets whether it is checked; without one it is unchecked.
 * - A text format that runs from one entry into the next is closed and opened again between them (see balanceFormats).
 * @param newId Creates the entry ids.
 * @returns null when the text doesn't fit the checklist limits.
 */
export function textToChecklist(text: string, newId: () => string): ChecklistItemData[] | null {
  if (text === "") {
    return []
  }

  const root: ChecklistItemData[] = []
  // The children list of the last entry at each depth; index 0 is the root list
  const parents: ChecklistItemData[][] = [root]
  let count = 0
  // The entry made last, and where its further lines start
  let previous: { item: ChecklistItemData, column: number } | undefined
  // Where each entry's text is in the given text
  const sources: EntrySource[] = []
  let offset = 0
  const codes = findCodes(text)
  const tables = findTables(text)

  for (const line of text.split("\n")) {
    const lineStart = offset
    offset += line.length + 1
    const spaces = /^ */.exec(line)![0].length
    const inCode = isCodeLine(codes, lineStart)

    if (previous && (inCode || spaces >= previous.column || isTableLine(tables, lineStart))) {
      const rest = inCode ? line : line.slice(Math.min(spaces, previous.column))
      // An entry that starts with a table has only its marker on the line before it
      previous.item.text = previous.item.text === "" && tables.some(table => table.start === lineStart) ? rest : `${previous.item.text}\n${rest}`
      sources.at(-1)!.end = lineStart + line.length
      if (previous.item.text.length > MAX_ITEM_TEXT_LENGTH) {
        return null
      }

      continue
    }

    const depth = Math.min(Math.floor(spaces / indentUnit.length), parents.length - 1, MAX_CHECKLIST_DEPTH - 1)
    let rest = line.slice(depth * indentUnit.length)
    const checked = rest.startsWith(checkedPrefix)
    if (checked || rest.startsWith(uncheckedPrefix)) {
      rest = rest.slice(checkedPrefix.length)
    }

    if (++count > MAX_CHECKLIST_ITEMS || rest.length > MAX_ITEM_TEXT_LENGTH) {
      return null
    }

    const item: ChecklistItemData = { id: newId(), text: rest, checked, collapsed: false, children: [] }
    parents[depth]!.push(item)
    parents.length = depth + 1
    parents.push(item.children)
    previous = { item, column: spaces + continuationIndent.length }
    sources.push({ item, start: lineStart + line.length - rest.length, end: lineStart + line.length })
  }

  return balanceFormats(text, sources) ? root : null
}

interface EntrySource {
  item: ChecklistItemData
  start: number
  end: number
}

/**
 * Text formats may run across lines, but each entry is formatted on its own: a format that runs past an entry is closed at its end and opened again at the next entry's start.
 * Entries without text are left alone, and so are separators, which tags would turn into text. Tags that don't pair up stay as they are.
 * A table's tags must stay alone on their lines, so in an entry that starts or ends with a table the tags go into its first or last cell.
 * @returns false when an entry gets longer than MAX_ITEM_TEXT_LENGTH.
 */
function balanceFormats(text: string, sources: readonly EntrySource[]): boolean {
  // A slider or a calculation never runs past its line
  const pairs = findFormatPairs(text).filter(pair => !isValuePair(pair))
  if (pairs.length === 0) {
    return true
  }

  for (const { item, start, end } of sources) {
    if (item.text.trim() === "" || isSeparatorLine(item.text)) {
      continue
    }

    // The pairs are ordered by their opening tags, so the tags added at the end close in the reverse order
    const reopened = pairs.filter(pair => pair.open.end <= start && pair.close.start >= start)
    const closed = pairs.filter(pair => pair.open.end <= end && pair.close.start >= end)
    if (reopened.length === 0 && closed.length === 0) {
      continue
    }

    const tables = findTables(item.text)
    const from = tables[0]?.start === 0 ? tables[0].source.rows[0]!.cells[0]!.start : 0
    const to = tables.at(-1)?.end === item.text.length ? tables.at(-1)!.source.rows.at(-1)!.cells.at(-1)!.end : item.text.length
    item.text = item.text.slice(0, from) +
      reopened.map(pair => text.slice(pair.open.start, pair.open.end)).join("") +
      item.text.slice(from, to) +
      closed.toReversed().map(pair => text.slice(pair.close.start, pair.close.end)).join("") +
      item.text.slice(to)

    if (item.text.length > MAX_ITEM_TEXT_LENGTH) {
      return false
    }
  }

  return true
}
// #endregion
