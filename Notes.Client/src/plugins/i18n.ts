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
      confirm: "Confirm",
      retry: "Retry",
      errors: {
        unknown: "An unexpected error occurred.",
        network: "Can't reach the server. Check your connection and try again.",
        InvalidRequest: "The request was invalid. Check the entered values.",
        Unauthorized: "Your session has ended. Please log in again.",
        DeviceErased: "This device was logged out and the notes on it were deleted, as asked on another device of the account.",
        Forbidden: "You don't have permission to do this.",
        ReauthenticationRequired: "Confirm your password to continue.",
        InvalidCredentials: "Wrong user name or password.",
        InvalidPassword: "The password is wrong.",
        TooManyFailedLogins: "Too many failed attempts. Try again in {minutes} min.",
        TwoFactorRequired: "A code from your authenticator app is needed.",
        InvalidTwoFactorCode: "The code is wrong or was already used. If the app's codes never work, check the clock of your phone.",
        TwoFactorChanged: "Two-factor authentication was already turned on or off elsewhere. Reload the page.",
        TwoFactorSetupExpired: "The setup has expired. Start it again.",
        RateLimited: "Too many requests. Wait a moment and try again.",
        MissingClientHeader: "The app sent an incomplete request. Reload the page.",
        ClientOutdated: "This version of the app is out of date. Reload the page to update it.",
        UserNameTaken: "This user name is already taken.",
        NotFound: "It no longer exists. Reload the page.",
        Self: "You can't change yourself here. Use Settings instead.",
        LastAdmin: "There must be at least one admin.",
        AppSessionRequired: "This only works in the Android app.",
        TooManyChanges: "Too many changes were sent at once.",
        IdConflict: "This item's id is already in use, so it can't be saved.",
        Invalid: "This item is invalid, so it can't be saved."
      },
      pages: {
        "/": "Notes",
        "/admin": "Admin",
        "/connect": "Connect an app",
        "/groups": "Groups",
        "/history": "History",
        "/login": "Log in",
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
      confirm: "Megerősítés",
      retry: "Újra",
      errors: {
        unknown: "Váratlan hiba történt.",
        network: "A szerver nem érhető el. Ellenőrizze a kapcsolatot, majd próbálja újra.",
        InvalidRequest: "Érvénytelen kérés. Ellenőrizze a megadott adatokat.",
        Unauthorized: "A munkamenete véget ért. Jelentkezzen be újra.",
        DeviceErased: "Ez az eszköz ki lett jelentkeztetve, és a rajta tárolt jegyzetek törlődtek, mert a fiók egy másik eszközén ezt kérték.",
        Forbidden: "Ehhez nincs jogosultsága.",
        ReauthenticationRequired: "A folytatáshoz erősítse meg a jelszavát.",
        InvalidCredentials: "Hibás felhasználónév vagy jelszó.",
        InvalidPassword: "A jelszó hibás.",
        TooManyFailedLogins: "Túl sok sikertelen próbálkozás. Próbálja újra {minutes} perc múlva.",
        TwoFactorRequired: "Szükség van egy kódra a hitelesítő alkalmazásából.",
        InvalidTwoFactorCode: "A kód hibás, vagy már felhasználta. Ha az alkalmazás kódjai sosem működnek, ellenőrizze a telefonja óráját.",
        TwoFactorChanged: "A kétlépcsős azonosítást máshol már be- vagy kikapcsolták. Töltse újra az oldalt.",
        TwoFactorSetupExpired: "A beállítás lejárt. Kezdje újra.",
        RateLimited: "Túl sok kérés. Várjon egy kicsit, majd próbálja újra.",
        MissingClientHeader: "Az alkalmazás hiányos kérést küldött. Töltse újra az oldalt.",
        ClientOutdated: "Az alkalmazás ezen verziója elavult. A frissítéshez töltse újra az oldalt.",
        UserNameTaken: "Ez a felhasználónév már foglalt.",
        NotFound: "Ez már nem létezik. Töltse újra az oldalt.",
        Self: "Saját magát itt nem módosíthatja. Használja a Beállításokat.",
        LastAdmin: "Legalább egy adminisztrátornak lennie kell.",
        AppSessionRequired: "Ez csak az Android alkalmazásban működik.",
        TooManyChanges: "Egyszerre túl sok módosítás lett elküldve.",
        IdConflict: "Ennek az elemnek az azonosítója már foglalt, ezért nem menthető.",
        Invalid: "Ez az elem érvénytelen, ezért nem menthető."
      },
      pages: {
        "/": "Jegyzetek",
        "/admin": "Adminisztráció",
        "/connect": "Alkalmazás csatlakoztatása",
        "/groups": "Csoportok",
        "/history": "Előzmények",
        "/login": "Bejelentkezés",
        "/settings": "Beállítások"
      }
    }
  }
})

export default i18n
