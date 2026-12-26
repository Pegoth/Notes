import type { ChecklistItemData } from "@/models/api.ts"
import { moveTickedDelay } from "@/services/tickMoves.ts"
import { useAppStore } from "@/stores/app.ts"
import { useNotesStore } from "@/stores/notes.ts"
import { placeTicked, toggleItemChecked } from "@/utils/checklistTree.ts"
import { clampNumber } from "@/utils/numberSetting.ts"

/**
 * Ticks checklist entries, and moves them for it as this device is set to (Settings, This device).
 */
export function useTicking() {
  const appStore = useAppStore()
  const notesStore = useNotesStore()
  const delay = () => clampNumber(appStore.moveTickedDelay, moveTickedDelay)

  // Ticks or unticks an entry. When nothing is to wait, the entry moves in the same change.
  function toggle(items: readonly ChecklistItemData[], id: string): ChecklistItemData[] {
    const toggled = toggleItemChecked(items, id)
    return appStore.moveTicked === "off" || delay() > 0 ? toggled : placeTicked(toggled, id, appStore.moveTicked === "separator") ?? toggled
  }

  // To call for a toggled entry of a stored note: it moves after the wait
  function moveLater(noteId: string, id: string) {
    if (appStore.moveTicked !== "off" && delay() > 0) {
      notesStore.moveTickedLater(noteId, id, delay() * 1000)
    }
  }

  return { toggle, moveLater }
}
