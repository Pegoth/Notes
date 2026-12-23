import { defaultLanguage, supportedLanguages } from "@/plugins/i18n.ts"

/**
 * The first language of a visitor's browser that the app has.
 */
export function getVisitorLanguage(languages: readonly string[]) {
  for (const language of languages) {
    const supported = supportedLanguages.find(l => l === language.toLowerCase().split("-", 1)[0])
    if (supported) {
      return supported
    }
  }

  return defaultLanguage
}

/**
 * The language and the theme of someone who only visits a public page: those of their browser, unless they have used the app in it.
 */
export function getVisitorSettings() {
  if (localStorage.getItem("app") !== null) {
    return
  }

  return {
    locale: getVisitorLanguage(navigator.languages),
    theme: globalThis.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light"
  } as const
}
