/* eslint-disable unicorn/no-this-outside-of-class */
import { defineStore } from "pinia"
import { defaultLanguage, type SupportedLanguages } from "@/plugins/i18n.ts"
import { moveTickedDelay } from "@/services/tickMoves.ts"
import { cardHeight, cardWidth } from "@/utils/cardSize.ts"
import { getVisitorSettings } from "@/utils/visitor.ts"

// Where ticked checklist entries go: they stay, or move to the end of their level, or only to the next separator there
export type MoveTicked = "off" | "bottom" | "separator"

// How tables are edited: only as text, as grids in the text of a note, or in a dialog, which checklists use for both
export type TableEditor = "off" | "inline" | "dialog"

// How the notes list shows its notes: a grid of cards that are all the same size, one full-width column of whole notes, or the layout of a dashboard
export type NotesViewMode = "card" | "continuous" | "dashboard"

export const useAppStore = defineStore("app", {
  state: () => ({
    // Only visiting a public page stores nothing: these are initial values, which are first stored with the visitor's own choice, and what is stored wins
    isDarkMode: getVisitorSettings()?.theme === "dark",
    isDrawerOpen: undefined as boolean | undefined,
    locale: (getVisitorSettings()?.locale ?? defaultLanguage) as SupportedLanguages,
    notesView: "card" as NotesViewMode,
    // The card view's card size in CSS pixels: the least width of the columns, and the height of every card
    cardWidth: cardWidth.default,
    cardHeight: cardHeight.default,
    // The dashboard the Dashboard view shows on this device; the first one when it is unset or gone
    dashboardId: null as string | null,
    // Whether the Dashboard view's drawer is open on this device
    dashboardDrawerOpen: true,
    // Whether only a card's Edit button opens the note; otherwise a click elsewhere on the card does too. Until it is set,
    // phone-sized screens start with Edit only, as before the setting existed
    openWithEditOnly: globalThis.matchMedia?.("(max-width: 599.98px)").matches ?? false,
    tableEditor: "inline" as TableEditor,
    // The ids of the notes whose tables were switched to text with the Table button on this device, until they are switched back
    tablesAsText: [] as string[],
    // Whether an entry ticked on this device moves, and after how many seconds (0: at once), so that one ticked by accident can be unticked before
    moveTicked: "off" as MoveTicked,
    moveTickedDelay: moveTickedDelay.default,
    openedMenuGroups: ["groups"] as string[],
    // Whether the server lets AI apps connect, as it last said: Settings lists Connected apps only then
    connectionsEnabled: false,
    // Whether the server has passkeys, as it last said: the login page and Settings show them only then
    passkeysEnabled: false
  }),
  getters: {
    theme(): "dark" | "light" {
      return this.isDarkMode ? "dark" : "light"
    }
  },
  persist: true
})
