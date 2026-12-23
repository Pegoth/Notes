import type { ChecklistItemData, DashboardItemData, NoteType } from "@/models/api.ts"
import { mergeChecklist } from "@/sync/checklistMerge.ts"
import { mergeText } from "@/sync/textMerge.ts"
import { itemsEqual } from "@/utils/checklistTree.ts"
import { dashboardItemsEqual, itemKey, layoutsEqual, scaleItems } from "@/utils/dashboardLayout.ts"

// The server's title limit
export const MAX_TITLE_LENGTH = 500

/**
 * The synced fields of a group.
 */
export interface GroupFields {
  deleted: boolean
  name: string
  sortKey: string
  // The group's notes are left out of the home page and the All widget
  hiddenFromHome: boolean
}

/**
 * The synced fields of a note. A text note has `text` and no `items`; a checklist has `items` and no `text`.
 */
export interface NoteFields {
  deleted: boolean
  groupId: string | null
  type: NoteType
  title: string
  text: string | null
  items: ChecklistItemData[] | null
  sortKey: string
  // Listed before the other notes
  pinned: boolean
}

/**
 * The synced fields of a dashboard. `items` place notes on the home page (`page` null) and on group pages, in cells of its grid.
 */
export interface DashboardFields {
  deleted: boolean
  name: string
  sortKey: string
  columns: number
  rows: number
  items: DashboardItemData[]
}

export interface NoteMergeResult {
  fields: NoteFields
  // The local changes couldn't be merged: `fields` is the server's version, and the local one goes to a conflict copy
  conflict: boolean
}

/**
 * What the sharing of a note means for merging it.
 */
export interface NoteAccess {
  // Other users have the note too, or it came from one
  shared: boolean
  // Only its owner may change the title and the content
  readOnly: boolean
}

type NoteContent = Pick<NoteFields, "type" | "text" | "items">

// #region Equality
/**
 * Two deleted groups are equal whatever their content, because a tombstone has none.
 */
export function groupsEqual(a: GroupFields, b: GroupFields): boolean {
  return a.deleted || b.deleted ? a.deleted === b.deleted : a.name === b.name && a.sortKey === b.sortKey && a.hiddenFromHome === b.hiddenFromHome
}

/**
 * Two deleted notes are equal whatever their content, because a tombstone has none.
 */
export function notesEqual(a: NoteFields, b: NoteFields): boolean {
  if (a.deleted || b.deleted) {
    return a.deleted === b.deleted
  }

  return a.groupId === b.groupId && a.title === b.title && a.sortKey === b.sortKey && a.pinned === b.pinned && contentEqual(a, b)
}

/**
 * Two deleted dashboards are equal whatever their content, because a tombstone has none. Items are compared in any order.
 */
export function dashboardsEqual(a: DashboardFields, b: DashboardFields): boolean {
  if (a.deleted || b.deleted) {
    return a.deleted === b.deleted
  }

  return a.name === b.name && a.sortKey === b.sortKey && a.columns === b.columns && a.rows === b.rows && layoutsEqual(a.items, b.items)
}

/**
 * Whether two notes say the same: what everyone who shares a note has in common. Which entries are collapsed belongs to each of them.
 */
export function isSameContent(a: NoteContent & { title: string }, b: NoteContent & { title: string }): boolean {
  return a.title === b.title && a.type === b.type && a.text === b.text && itemsEqual(a.items, b.items, true)
}

function contentEqual(a: NoteContent, b: NoteContent) {
  return a.type === b.type && a.text === b.text && itemsEqual(a.items, b.items)
}
// #endregion

// #region Merging
/**
 * Merges a group changed on both sides since `base` (null: no common version).
 */
export function mergeGroup(base: GroupFields | null, local: GroupFields, server: GroupFields): GroupFields {
  const shortcut = mergeShortcut(base, local, server, groupsEqual)
  if (shortcut) {
    return shortcut
  }

  // An edit beats a delete
  if (local.deleted) {
    return server
  }
  if (server.deleted) {
    return local
  }

  return {
    deleted: false,
    name: pick(base?.name, local.name, server.name),
    sortKey: pick(base?.sortKey, local.sortKey, server.sortKey),
    hiddenFromHome: pick(base?.hiddenFromHome, local.hiddenFromHome, server.hiddenFromHome)
  }
}

/**
 * Merges a dashboard changed on both sides since `base` (null: no common version). The fields merge like a group's. The items are first scaled to the
 * merged grid size from each side's own, then merged one by one, keyed by page and note: a side that changed an item since base wins (local first), and
 * a removal stands unless the other side changed the item. Overlaps are left to the grid, so a dashboard never conflicts.
 */
export function mergeDashboard(base: DashboardFields | null, local: DashboardFields, server: DashboardFields): DashboardFields {
  const shortcut = mergeShortcut(base, local, server, dashboardsEqual)
  if (shortcut) {
    return shortcut
  }

  // An edit beats a delete
  if (local.deleted) {
    return server
  }
  if (server.deleted) {
    return local
  }

  // A tombstone has no layout to compare with
  const previous = base?.deleted ? null : base
  const size = {
    columns: pick(previous?.columns, local.columns, server.columns),
    rows: pick(previous?.rows, local.rows, server.rows)
  }
  const keyed = (fields: DashboardFields | null) => new Map(fields ? scaleItems(fields.items, fields, size).map(item => [itemKey(item), item]) : [])
  const baseItems = keyed(previous)
  const localItems = keyed(local)
  const serverItems = keyed(server)

  const items: DashboardItemData[] = []
  for (const key of new Set([...localItems.keys(), ...serverItems.keys()])) {
    const before = baseItems.get(key)
    const mine = localItems.get(key)
    const theirs = serverItems.get(key)
    const item = dashboardItemsEqual(mine, before) || (!mine && !dashboardItemsEqual(theirs, before)) ? theirs : mine
    if (item) {
      items.push(item)
    }
  }

  return {
    deleted: false,
    name: pick(previous?.name, local.name, server.name),
    sortKey: pick(previous?.sortKey, local.sortKey, server.sortKey),
    ...size,
    items
  }
}

/**
 * Merges a note changed on both sides since `base` (null: no common version), by the merge rules in docs/architecture/sync.md.
 */
export function mergeNote(base: NoteFields | null, local: NoteFields, server: NoteFields, access?: NoteAccess): NoteMergeResult {
  if (access?.shared && !(local.deleted && server.deleted)) {
    // The delete of a shared note wins, or someone who keeps typing in theirs could bring it back. They keep theirs, and the history has this one
    if (local.deleted) {
      return { fields: local, conflict: false }
    }
    // Also a delete on another device of the user, unless there is text here that nobody else has
    if (server.deleted && base && isSameContent(local, base)) {
      return { fields: server, conflict: false }
    }
  }

  if (access?.readOnly && !local.deleted && !server.deleted) {
    return mergeReadOnlyNote(base, local, server)
  }

  const shortcut = mergeShortcut(base, local, server, notesEqual)
  if (shortcut) {
    return { fields: shortcut, conflict: false }
  }

  // An edit beats a delete
  if (local.deleted) {
    return { fields: server, conflict: false }
  }
  if (server.deleted) {
    return { fields: local, conflict: false }
  }

  // A tombstone has no content to merge against
  const common = base?.deleted ? null : base
  const content = mergeContent(common, local, server)
  if (!content) {
    return { fields: server, conflict: true }
  }

  return {
    fields: {
      deleted: false,
      groupId: pick(common?.groupId, local.groupId, server.groupId),
      title: pick(common?.title, local.title, server.title),
      sortKey: pick(common?.sortKey, local.sortKey, server.sortKey),
      pinned: pick(common?.pinned, local.pinned, server.pinned),
      ...content
    },
    conflict: false
  }
}

/**
 * Merges a note whose content only its owner may change: the server's stands. Text written here before the note became read-only goes to a conflict copy.
 * The rest of the note (group, order, pin, collapsed entries) is the user's own and merges as usual.
 */
function mergeReadOnlyNote(base: NoteFields | null, local: NoteFields, server: NoteFields): NoteMergeResult {
  const common = base?.deleted ? null : base
  const isEdited = !isSameContent(local, server) && !(common && isSameContent(local, common))
  return {
    fields: {
      deleted: false,
      groupId: pick(common?.groupId, local.groupId, server.groupId),
      title: server.title,
      sortKey: pick(common?.sortKey, local.sortKey, server.sortKey),
      pinned: pick(common?.pinned, local.pinned, server.pinned),
      ...(isEdited ? undefined : mergeContent(common, local, server)) ?? contentOf(server)
    },
    conflict: isEdited
  }
}

/**
 * The note that keeps the local version after a failed merge: the same content with a suffixed title, sorted after `sortKey`.
 */
export function conflictCopy(local: NoteFields, suffix: string, sortKey: string): NoteFields {
  const title = local.title ? local.title.slice(0, MAX_TITLE_LENGTH - suffix.length) + suffix : suffix.trim()
  return { ...local, deleted: false, title, sortKey }
}

/**
 * The cases that need no field rules: equal sides, deleted on both sides, or only one side changed.
 */
function mergeShortcut<T extends { deleted: boolean }>(base: T | null, local: T, server: T, equal: (a: T, b: T) => boolean): T | undefined {
  // This also covers a delete on both sides: the server's tombstone is kept
  if (equal(local, server)) {
    return server
  }
  if (base && equal(local, base)) {
    return server
  }
  if (base && equal(server, base)) {
    return local
  }
  return undefined
}

/**
 * Merges the type and content of two live notes. Undefined means they can't be merged.
 */
function mergeContent(base: NoteFields | null, local: NoteFields, server: NoteFields): NoteContent | undefined {
  if (contentEqual(local, server)) {
    return contentOf(server)
  }
  if (base && contentEqual(local, base)) {
    return contentOf(server)
  }
  if (base && contentEqual(server, base)) {
    return contentOf(local)
  }

  // Both sides changed the content, and at least one of them changed the type
  if (local.type !== server.type || (base && base.type !== local.type)) {
    return undefined
  }

  if (local.type === "Text") {
    const text = mergeText(base?.text ?? "", local.text ?? "", server.text ?? "")
    return text === undefined ? undefined : { type: "Text", text, items: null }
  }

  const merged = mergeChecklist(base?.items ?? [], local.items ?? [], server.items ?? [])
  return merged.ok ? { type: "Checklist", text: null, items: merged.items } : undefined
}

function contentOf(note: NoteFields): NoteContent {
  return { type: note.type, text: note.text, items: note.items }
}

// The local value wins if it changed relative to the base (undefined: there is no base)
function pick<T>(base: T | undefined, local: T, server: T): T {
  return base !== undefined && local === base ? server : local
}
// #endregion
