import type { ChecklistItemData, NoteType } from "@/models/api.ts"
import type { NoteFields } from "@/sync/merge.ts"
import { v7 as uuidv7 } from "uuid"
import { checklistToText, hasItemText, textToChecklist } from "@/utils/checklistTree.ts"

// The server's limits
export const MAX_TEXT_LENGTH = 100_000
export const MAX_GROUP_NAME_LENGTH = 100

export type NoteContent = Pick<NoteFields, "type" | "text" | "items">

/**
 * A note is empty when its title is blank and it has blank text or no checklist entry with text.
 */
export function isNoteEmpty(note: Pick<NoteFields, "title"> & NoteContent): boolean {
  if (note.title.trim() !== "") {
    return false
  }

  return note.type === "Text" ? (note.text ?? "").trim() === "" : !hasItemText(note.items ?? [])
}

/**
 * Every text of the content: a text note's text, or every checklist entry's, collapsed ones included.
 */
export function contentTexts(content: NoteContent): string[] {
  if (content.type === "Text") {
    return [content.text ?? ""]
  }

  const texts: string[] = []
  function add(items: readonly ChecklistItemData[]) {
    for (const item of items) {
      texts.push(item.text)
      add(item.children)
    }
  }

  add(content.items ?? [])
  return texts
}

/**
 * The content of an empty note of the given type.
 */
export function emptyContent(type: NoteType): NoteContent {
  return type === "Text" ? { type, text: "", items: null } : { type, text: null, items: [] }
}

/**
 * Converts a note's content to the other type. Only the entry ids and collapsed flags are lost.
 * @returns null when the result wouldn't fit the server's limits.
 */
export function convertContent(content: NoteContent, type: NoteType): NoteContent | null {
  if (content.type === type) {
    return content
  }

  if (type === "Text") {
    const text = checklistToText(content.items ?? [])
    return text.length > MAX_TEXT_LENGTH ? null : { type, text, items: null }
  }

  const items = textToChecklist(content.text ?? "", uuidv7)
  return items ? { type, text: null, items } : null
}
