import type { ChecklistItemData, PublicItemData } from "@/models/api.ts"

/**
 * The entries of a public note as the app shows them. The server sends no ids and doesn't say what the owner has collapsed, so they get new ones and start open.
 */
export function toChecklistItems(items: PublicItemData[], parentId = ""): ChecklistItemData[] {
  return items.map(({ text, checked, children }, index) => {
    const id = `${parentId}${index}`
    return { id, text, checked, collapsed: false, children: toChecklistItems(children, `${id}.`) }
  })
}
