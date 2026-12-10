import type { LocaleMessages } from "vuetify/framework"
import { createI18n } from "vue-i18n"
import { en, hu } from "vuetify/locale"

export const defaultLanguage = "en"
export const supportedLanguages = ["en", "hu"]
export type SupportedLanguages = "en" | "hu"
export const messages: LocaleMessages = { en, hu }

const i18n = createI18n({
  locale: defaultLanguage,
  fallbackLocale: defaultLanguage,
  missingWarn: false,
  fallbackWarn: false,
  legacy: false,
  datetimeFormats: {
    en: {
      shortDateTime: {
        dateStyle: "short",
        timeStyle: "short"
      }
    },
    hu: {
      shortDateTime: {
        dateStyle: "short",
        timeStyle: "short"
      }
    }
  },
  messages: {
    en: {
      required: "The field {field} is required.",
      loading: "Loading...",
      error: "Error",
      delete: "Delete",
      cancel: "Cancel",
      save: "Save",
      close: "Close",
      back: "Back",
      edit: "Edit",
      errors: {
        unknown: "An unexpected error occurred."
      },
      pages: {
        "/": "Notes",
        "/groups": "Groups",
        "/settings": "Settings"
      }
    },
    hu: {
      required: "A(z) {field} mező kitöltése kötelező.",
      loading: "Betöltés...",
      error: "Hiba",
      delete: "Törlés",
      cancel: "Mégse",
      save: "Mentés",
      close: "Bezárás",
      back: "Vissza",
      edit: "Szerkesztés",
      errors: {
        unknown: "Váratlan hiba történt."
      },
      pages: {
        "/": "Jegyzetek",
        "/groups": "Csoportok",
        "/settings": "Beállítások"
      }
    }
  }
})

export default i18n
