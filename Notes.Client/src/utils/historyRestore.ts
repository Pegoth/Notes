import type { ChecklistItemData } from "@/models/api.ts"
import type { NoteSnapshot } from "@/utils/noteDiff.ts"
import { mergeNote, type NoteFields } from "@/sync/merge.ts"
import { snapshotOf } from "@/utils/historyState.ts"

function fieldsOf(snapshot: NoteSnapshot): NoteFields {
  // Only the content takes part; the placement is the same on all sides, so the merge keeps it
  return { deleted: false, groupId: null, sortKey: "a", pinned: false, type: snapshot.type, title: snapshot.title, text: snapshot.text ?? null, items: snapshot.items ?? null }
}

interface EntryState {
  text: string
  checked: boolean
}

function entries(items: readonly ChecklistItemData[] | null | undefined): Map<string, EntryState> {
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
function checklistTouchedLater(before: NoteSnapshot, after: NoteSnapshot, now: NoteSnapshot): boolean {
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

/**
 * Undoes one change and keeps every later edit, like `git revert`: a 3-way merge of the note now with the note before the change, based on
 * the note right after it.
 * @returns The note's new content, or undefined when later edits touched the same text, title or entries, or the type changed in between.
 */
export function undoChange(before: NoteSnapshot, after: NoteSnapshot, now: NoteSnapshot): NoteSnapshot | undefined {
  if (before.title !== after.title && now.title !== after.title) {
    return undefined
  }

  if (before.type === "Checklist" && after.type === "Checklist" && now.type === "Checklist" && checklistTouchedLater(before, after, now)) {
    return undefined
  }

  const merged = mergeNote(fieldsOf(after), fieldsOf(now), fieldsOf(before))
  return merged.conflict ? undefined : snapshotOf(merged.fields)
}
