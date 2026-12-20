/* eslint-disable unicorn/no-this-outside-of-class */
import { defineStore } from "pinia"
import { defaultLanguage, type SupportedLanguages } from "@/plugins/i18n.ts"

// How the notes list shows its notes: a grid of cards of limited height, or one full-width column of whole notes
export type NotesViewMode = "card" | "continuous"

export const useAppStore = defineStore("app", {
  state: () => ({
    isDarkMode: false,
    isDrawerOpen: undefined as boolean | undefined,
    locale: defaultLanguage as SupportedLanguages,
    notesView: "card" as NotesViewMode,
    // Whether only a card's Edit button opens the note; otherwise a click elsewhere on the card does too. Until it is set,
    // phone-sized screens start with Edit only, as before the setting existed
    openWithEditOnly: globalThis.matchMedia?.("(max-width: 599.98px)").matches ?? false,
    openedMenuGroups: ["groups"] as string[],
    // Whether the server lets AI apps connect, as it last said: Settings lists Connected apps only then
    connectionsEnabled: false
  }),
  getters: {
    theme(): "dark" | "light" {
      return this.isDarkMode ? "dark" : "light"
    }
  },
  persist: true
})
