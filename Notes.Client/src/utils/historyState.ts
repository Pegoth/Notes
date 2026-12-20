import type { GroupRecord, NoteRecord, VersionGroupRecord, VersionNoteRecord } from "@/db/database.ts"
import type { GroupSnapshotData, NoteSnapshotData, VersionChangeKind } from "@/models/api.ts"
import type { GroupFields, NoteFields } from "@/sync/merge.ts"
import { bodyEqual } from "@/utils/noteDiff.ts"

// A note or a group at one moment
export type NoteState = Omit<NoteFields, "deleted">
export type GroupState = Omit<GroupFields, "deleted">

export type ChangeKind = Exclude<VersionChangeKind, "Unchanged">

/**
 * What a version, or the edits not synced yet, did to one note.
 */
export interface NoteChange {
  noteId: string
  kind: ChangeKind
  // Null when it was created or restored
  before: NoteState | null
  // Null when it was deleted
  after: NoteState | null
}

export interface GroupChange {
  groupId: string
  kind: ChangeKind
  before: GroupState | null
  after: GroupState | null
  // The notes that a delete left without a group, or that came back with the group, and weren't changed otherwise
  notes: { id: string, title: string }[]
}

export interface Changes {
  groups: GroupChange[]
  notes: NoteChange[]
}

// #region States
export function noteState(source: NoteSnapshotData): NoteState {
  return {
    groupId: source.groupId ?? null,
    type: source.type,
    title: source.title,
    text: source.text ?? null,
    items: source.items ?? null,
    sortKey: source.sortKey,
    pinned: source.pinned
  }
}

export function groupState({ name, hiddenFromHome, sortKey }: GroupSnapshotData): GroupState {
  return { name, hiddenFromHome, sortKey }
}

/**
 * The note after a change. The history holds the body once when it didn't change, in `before`.
 */
function stateAfter({ before, after }: VersionNoteRecord): NoteState | null {
  if (!after) {
    return null
  }

  const state = noteState(after)
  return before && state.text === null && state.items === null ? { ...state, text: before.text ?? null, items: before.items ?? null } : state
}

// The order isn't a change, and neither is which entries are collapsed
function isNoteChanged(a: NoteState, b: NoteState) {
  return a.groupId !== b.groupId || isChangedInside(a, b)
}

function isChangedInside(a: NoteState, b: NoteState) {
  return a.title !== b.title || a.pinned !== b.pinned || !bodyEqual(a, b)
}

function isGroupChanged(a: GroupState, b: GroupState) {
  return a.name !== b.name || a.hiddenFromHome !== b.hiddenFromHome
}
// #endregion

/**
 * Whether a change is a note leaving the group because that was deleted.
 */
export function isRemovedWithGroup(change: { kind: VersionChangeKind, before?: NoteSnapshotData | null, after?: NoteSnapshotData | null }, groupId: string): boolean {
  return change.kind === "Edited" && change.before?.groupId === groupId && change.after != null && change.after.groupId == null
}

/**
 * Moves the notes that only left or came back with their group from the notes' changes to the group's, so they don't need a card each.
 */
function attachNotes(groups: GroupChange[], notes: NoteChange[]): Changes {
  const attached = new Set<NoteChange>()
  for (const group of groups) {
    for (const note of notes) {
      const follows = group.kind === "Deleted"
        ? isRemovedWithGroup(note, group.groupId)
        : group.kind === "Restored" && note.kind === "Edited" && note.before?.groupId === null && note.after?.groupId === group.groupId
      if (follows && !isChangedInside(note.before!, note.after!)) {
        group.notes.push({ id: note.noteId, title: note.after!.title })
        attached.add(note)
      }
    }
  }

  return { groups, notes: notes.filter(note => !attached.has(note)) }
}

/**
 * What a version changed, in the order of its first changes. Edits that were taken back are left out.
 */
export function versionChanges(groups: readonly VersionGroupRecord[], notes: readonly VersionNoteRecord[]): Changes {
  const groupChanges: GroupChange[] = []
  for (const { groupId, kind, before, after } of groups.toSorted((a, b) => a.id - b.id)) {
    if (kind !== "Unchanged") {
      groupChanges.push({ groupId, kind, before: before ? groupState(before) : null, after: after ? groupState(after) : null, notes: [] })
    }
  }

  const noteChanges: NoteChange[] = []
  for (const record of notes.toSorted((a, b) => a.id - b.id)) {
    if (record.kind !== "Unchanged") {
      noteChanges.push({ noteId: record.noteId, kind: record.kind, before: record.before ? noteState(record.before) : null, after: stateAfter(record) })
    }
  }

  return attachNotes(groupChanges, noteChanges)
}

/**
 * The local edits the server doesn't have yet: every unsynced note and group compared with its last synced state.
 */
export function unsyncedChanges(groups: readonly GroupRecord[], notes: readonly NoteRecord[]): Changes {
  const titles = new Map(notes.filter(note => !note.deleted).map(note => [note.id, note.title]))
  const groupChanges: GroupChange[] = []
  for (const group of groups) {
    const change = unsyncedChange(group, groupState, isGroupChanged)
    if (change) {
      // A delete takes the notes out of the group in their synced state too, so they don't show as changed themselves
      const removed = change.kind === "Deleted" ? group.removedNoteIds ?? [] : []
      groupChanges.push({ groupId: group.id, ...change, notes: removed.filter(id => titles.has(id)).map(id => ({ id, title: titles.get(id)! })) })
    }
  }

  const noteChanges: NoteChange[] = []
  for (const note of notes) {
    const change = unsyncedChange(note, noteState, isNoteChanged)
    if (change) {
      noteChanges.push({ noteId: note.id, ...change })
    }
  }

  return attachNotes(groupChanges, noteChanges)
}

function unsyncedChange<F extends { deleted: boolean }, S>(
  record: F & { dirty: 0 | 1, base: F | null },
  state: (source: F) => S,
  isChanged: (a: S, b: S) => boolean
): { kind: ChangeKind, before: S | null, after: S | null } | undefined {
  if (!record.dirty) {
    return undefined
  }

  const before = record.base && !record.base.deleted ? state(record.base) : null
  if (record.deleted) {
    return before ? { kind: "Deleted", before, after: null } : undefined
  }

  const after = state(record)
  if (!before) {
    return { kind: record.base ? "Restored" : "Created", before, after }
  }

  return isChanged(before, after) ? { kind: "Edited", before, after } : undefined
}
