import type { ChecklistItemData } from "@/models/api.ts"
import type { GroupState, NoteState } from "@/utils/historyState.ts"
import { mergeNote, type NoteFields } from "@/sync/merge.ts"
import { bodyEqual } from "@/utils/noteDiff.ts"

export type NotePart = "title" | "body" | "pin" | "group"
export type GroupPart = "name" | "hidden"

/**
 * A part that restoring or undoing would change, to be picked on its own.
 */
export interface PartOption<P extends string> {
  part: P
  // Why it can't be picked: a later edit changed the same part, the group doesn't exist any more, or only the owner of a shared note may change it
  blocked?: "changedLater" | "groupGone" | "readOnly"
}

/**
 * What restoring or undoing would do.
 */
export interface RestorePlan<S, P extends string> {
  // The state without any picked part: the one now, or for something deleted what comes back in any case
  from: S
  // Where each picked part comes from
  to: S
  options: PartOption<P>[]
}

// #region Notes
/**
 * Takes the picked parts of a note from another state. The order stays.
 */
export function withNoteParts(from: NoteState, to: NoteState, parts: ReadonlySet<NotePart>): NoteState {
  return {
    ...from,
    ...parts.has("title") && { title: to.title },
    ...parts.has("body") && { type: to.type, text: to.text, items: to.items },
    ...parts.has("pin") && { pinned: to.pinned },
    ...parts.has("group") && { groupId: to.groupId }
  }
}

function groupOption(groupId: string | null, liveGroupIds: ReadonlySet<string>): PartOption<NotePart> {
  return { part: "group", ...groupId !== null && !liveGroupIds.has(groupId) && { blocked: "groupGone" } }
}

/**
 * Restores a note as it was at some point.
 * @param now Null when it is deleted: then its title and body come back in any case.
 * @param readOnly The note is shared by another user, who alone may change its title and body.
 */
export function planNoteRestore(now: NoteState | null, to: NoteState, liveGroupIds: ReadonlySet<string>, readOnly = false): RestorePlan<NoteState, NotePart> {
  const from = now ?? { ...to, pinned: false, groupId: null }
  const options: PartOption<NotePart>[] = []
  if (from.title !== to.title) {
    options.push({ part: "title", ...readOnly && { blocked: "readOnly" } })
  }

  if (!bodyEqual(from, to)) {
    options.push({ part: "body", ...readOnly && { blocked: "readOnly" } })
  }

  if (from.pinned !== to.pinned) {
    options.push({ part: "pin" })
  }

  if (from.groupId !== to.groupId) {
    options.push(groupOption(to.groupId, liveGroupIds))
  }

  return { from, to, options }
}

/**
 * Undoes one change of a note and keeps every later edit, like `git revert`. A part that was changed again later can't be undone.
 */
export function planNoteUndo(before: NoteState, after: NoteState, now: NoteState, liveGroupIds: ReadonlySet<string>, readOnly = false): RestorePlan<NoteState, NotePart> {
  const to = { ...now }
  const options: PartOption<NotePart>[] = []
  if (before.title !== after.title && now.title !== before.title) {
    to.title = before.title
    options.push({ part: "title", ...readOnly ? { blocked: "readOnly" } : now.title !== after.title && { blocked: "changedLater" } })
  }

  if (!bodyEqual(before, after) && !bodyEqual(now, before)) {
    const body = readOnly ? undefined : undoBody(before, after, now)
    if (readOnly) {
      options.push({ part: "body", blocked: "readOnly" })
    } else if (!body) {
      options.push({ part: "body", blocked: "changedLater" })
    } else if (!bodyEqual(body, now)) {
      Object.assign(to, body)
      options.push({ part: "body" })
    }
  }

  if (before.pinned !== after.pinned && now.pinned !== before.pinned) {
    to.pinned = before.pinned
    options.push({ part: "pin" })
  }

  if (before.groupId !== after.groupId && now.groupId !== before.groupId) {
    to.groupId = before.groupId
    options.push(now.groupId === after.groupId ? groupOption(before.groupId, liveGroupIds) : { part: "group", blocked: "changedLater" })
  }

  return { from: now, to, options }
}

type NoteBody = Pick<NoteState, "type" | "text" | "items">

/**
 * Undoes a change of a body: a 3-way merge of the body now with the one before the change, based on the one right after it.
 * @returns Undefined when later edits touched the same text or entries, or the type changed in between.
 */
export function undoBody(before: NoteBody, after: NoteBody, now: NoteBody): NoteBody | undefined {
  if (before.type === "Checklist" && after.type === "Checklist" && now.type === "Checklist" && isChecklistTouchedLater(before, after, now)) {
    return undefined
  }

  const { fields, conflict } = mergeNote(fieldsOf(after), fieldsOf(now), fieldsOf(before))
  return conflict ? undefined : { type: fields.type, text: fields.text, items: fields.items }
}

// Only the body takes part: the rest is the same on all sides
function fieldsOf({ type, text, items }: NoteBody): NoteFields {
  return { deleted: false, groupId: null, sortKey: "a", pinned: false, title: "", type, text, items }
}

interface EntryState {
  text: string
  checked: boolean
}

function entries(items: readonly ChecklistItemData[] | null): Map<string, EntryState> {
  const result = new Map<string, EntryState>()
  const visit = (list: readonly ChecklistItemData[]) => {
    for (const item of list) {
      result.set(item.id, { text: item.text, checked: item.checked })
      visit(item.children)
    }
  }

  visit(items ?? [])
  return result
}

function sameEntry(a: EntryState | undefined, b: EntryState | undefined) {
  return a?.text === b?.text && a?.checked === b?.checked
}

/**
 * Whether a later edit touched what the change did: an entry the change added, removed, edited or ticked differs now from right after it.
 * The checklist merge would keep the later edit silently; undoing it should say so instead, as `git revert` does. Moves aren't checked.
 */
function isChecklistTouchedLater(before: NoteBody, after: NoteBody, now: NoteBody): boolean {
  const older = entries(before.items)
  const changed = entries(after.items)
  const current = entries(now.items)
  for (const id of new Set([...older.keys(), ...changed.keys()])) {
    if (!sameEntry(older.get(id), changed.get(id)) && !sameEntry(current.get(id), changed.get(id))) {
      return true
    }
  }

  return false
}
// #endregion

// #region Groups
/**
 * Takes the picked parts of a group from another state. The order stays.
 */
export function withGroupParts(from: GroupState, to: GroupState, parts: ReadonlySet<GroupPart>): GroupState {
  return { ...from, ...parts.has("name") && { name: to.name }, ...parts.has("hidden") && { hiddenFromHome: to.hiddenFromHome } }
}

/**
 * Restores a group as it was at some point.
 * @param now Null when it is deleted: then its name comes back in any case.
 */
export function planGroupRestore(now: GroupState | null, to: GroupState): RestorePlan<GroupState, GroupPart> {
  const from = now ?? { ...to, hiddenFromHome: false }
  const options: PartOption<GroupPart>[] = []
  if (from.name !== to.name) {
    options.push({ part: "name" })
  }

  if (from.hiddenFromHome !== to.hiddenFromHome) {
    options.push({ part: "hidden" })
  }

  return { from, to, options }
}

/**
 * Undoes one change of a group and keeps every later edit.
 */
export function planGroupUndo(before: GroupState, after: GroupState, now: GroupState): RestorePlan<GroupState, GroupPart> {
  const to = { ...now }
  const options: PartOption<GroupPart>[] = []
  if (before.name !== after.name && now.name !== before.name) {
    to.name = before.name
    options.push({ part: "name", ...now.name !== after.name && { blocked: "changedLater" } })
  }

  if (before.hiddenFromHome !== after.hiddenFromHome && now.hiddenFromHome !== before.hiddenFromHome) {
    to.hiddenFromHome = before.hiddenFromHome
    options.push({ part: "hidden" })
  }

  return { from: now, to, options }
}
// #endregion
