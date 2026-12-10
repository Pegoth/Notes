/* eslint-disable unicorn/no-this-outside-of-class */
import { defineStore } from "pinia"
import { defaultLanguage, type SupportedLanguages } from "@/plugins/i18n.ts"

export const useAppStore = defineStore("app", {
  state: () => ({
    isDarkMode: false,
    isDrawerOpen: undefined as boolean | undefined,
    locale: defaultLanguage as SupportedLanguages,
    groupsOpen: true
  }),
  getters: {
    theme(): "dark" | "light" {
      return this.isDarkMode ? "dark" : "light"
    }
  },
  persist: true
})
