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
 * The language and the theme that a public link's page starts with: those of the visitor's browser. Undefined on the app's own pages.
 */
export function getVisitorSettings() {
  if (!/^\/public\/?$/i.test(globalThis.location?.pathname ?? "")) {
    return
  }

  return {
    locale: getVisitorLanguage(navigator.languages),
    theme: globalThis.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light"
  } as const
}
