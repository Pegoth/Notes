// Checked in order: Edge and Opera also contain "Chrome", Chrome also contains "Safari"
const browsers: [RegExp, string][] = [
  [/Edg(?:e|A|iOS)?\//, "Edge"],
  [/OPR\/|Opera/, "Opera"],
  [/Firefox\/|FxiOS\//, "Firefox"],
  [/Chrome\/|CriOS\//, "Chrome"],
  [/Safari\//, "Safari"]
]

const systems: [RegExp, string][] = [
  [/Android/, "Android"],
  [/iPhone|iPad|iPod/, "iOS"],
  [/Windows/, "Windows"],
  [/Mac OS X|Macintosh/, "macOS"],
  [/CrOS/, "ChromeOS"],
  [/Linux/, "Linux"]
]

/**
 * A short "Browser · System" description of a user agent, or undefined when neither is recognized.
 */
export function describeUserAgent(userAgent: string | null | undefined) {
  if (!userAgent) {
    return undefined
  }

  const browser = browsers.find(([pattern]) => pattern.test(userAgent))?.[1]
  const system = systems.find(([pattern]) => pattern.test(userAgent))?.[1]

  return [browser, system].filter(Boolean).join(" · ") || undefined
}
