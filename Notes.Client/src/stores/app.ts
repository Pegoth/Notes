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
    openedMenuGroups: ["groups"] as string[]
  }),
  getters: {
    theme(): "dark" | "light" {
      return this.isDarkMode ? "dark" : "light"
    }
  },
  persist: true
})
