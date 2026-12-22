/**
 * The addresses that become links, and the check that a link's text doesn't name another site than the one it opens.
 * White space is spelled out, because \s differs between JavaScript and .NET; without the u flag \w, \d and the i flag take only ASCII letters and digits.
 * Notes.Droid/Formatting/LinkHost.cs is a port of this file: both are checked against textFormat.cases.json.
 */

export interface AddressRange {
  start: number
  end: number
  host: string
}

// White space and control characters
const SPACE = String.raw`\x00-\x20\x7F-\xA0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000`
// Characters that show nothing or turn the text's direction
const INVISIBLE = String.raw`\u00AD\u034F\u061C\u115F\u1160\u17B4\u17B5\u180B-\u180F\u200B-\u200F\u202A-\u202E\u2060-\u206F\u3164\uFE00-\uFE0F\uFEFF\uFFA0`
// The letters outside ASCII, more or less: no spaces, punctuation or symbols
const LETTER = String.raw`\u00C0-\u167F\u1681-\u1FFF\u2C00-\u2DFF\u3005-\u3007\u3021-\u3029\u3031-\uDFFF\uF900-\uFDFF\uFE70-\uFEFC\uFF10-\uFF19\uFF21-\uFF3A\uFF66-\uFFDC`
const LABEL = String.raw`[\w${LETTER}-]+`
// What an address runs to in a text: white space, or a character that can't be in one
const REST = String.raw`[^${SPACE}<>"{}\u0060]*`
const HOST = String.raw`${LABEL}(?:\.${LABEL})*`

// The whole address: http or https, a plain host (no user name, "%" or "\", which programs read differently), a port, and a path without white space
const ADDRESS = new RegExp(String.raw`^https?://(${HOST})(?::\d{1,5})?(?:[/?#][^${SPACE}<>"{}\\\u0060]*)?$`, "i")
// eslint-disable-next-line no-misleading-character-class -- single code units are meant
const HIDDEN = new RegExp(String.raw`[${INVISIBLE}]|\uDB40[\uDC00-\uDFFF]`, "g")
// eslint-disable-next-line no-misleading-character-class
const HAS_HIDDEN = new RegExp(HIDDEN.source)
const ONLY_SPACE = new RegExp(`^[${SPACE}]*$`)

// The characters the path of an address can't hold as they are
const UNSAFE = new RegExp(String.raw`[${SPACE}<>"{}\\\u0060]`, "g")

const PLAIN = new RegExp(`https?://${REST}`, "gi")
// The punctuation of the sentence around an address
const CLOSING = /[.,;:!?*'"\u00AB\u00BB\u2018-\u201F\u2026]$/

// What may name a site in a link's text: an address with its scheme, or a word that may be a host alone, with the port and the path after it
const NAMED = new RegExp(`https?://${REST}|${HOST}`, "gi")
const PORT_AND_PATH = new RegExp(String.raw`(?::\d+)?[/?#]${REST}`, "y")
// The end of the part that holds the host
const HOST_END = /[/?#\\',;!()[\]|^\u00AB\u00BB\u2018-\u201F\u2026]/
// Characters that browsers take for the dot of a host, or that look like it
const DOTS = /[\u2024\u3002\uFF0E\uFF61]/g
// A top level domain at the start of a label: "com", and "com" in "com-on". An emoji after a full stop isn't one.
const TOP_LEVEL = new RegExp(String.raw`^(?![\uD83C-\uD83E])(?:xn--[a-z\d-]+|[a-z${LETTER}]{2,}(?=[_-]|$))`, "i")

/**
 * The endings of file names that aren't also top level domains, so "report.pdf" names no site ("readme.md" and "backup.zip" do).
 */
export const FILE_TYPES: readonly string[] = [
  "apk", "avi", "bat", "bmp", "cfg", "conf", "cpp", "cs", "csproj", "css", "csv", "dll", "doc", "docx", "dxf", "epub", "exe", "flac", "gif", "gz", "heic", "htm", "html", "ico", "ics", "ini", "iso",
  "jar", "jpeg", "jpg", "js", "json", "jsx", "log", "mjs", "mkv", "msi", "odp", "ods", "odt", "ogg", "pdf", "png", "ppt", "pptx", "psd", "rar", "rtf", "scss", "sln", "slnx", "sql", "stl", "svg",
  "tar", "tif", "tiff", "ts", "tsv", "tsx", "txt", "vue", "wav", "webm", "webp", "xaml", "xls", "xlsx", "xml", "yaml", "yml"
]

/**
 * The host of an address that can be a link; undefined for anything else.
 */
export function readAddressHost(address: string): string | undefined {
  return HAS_HIDDEN.test(address) ? undefined : ADDRESS.exec(address)?.[1]
}

/**
 * What was typed as an address, as one that can be a link: https:// is added when there is no scheme, and characters that can't be in an address are encoded.
 * @returns undefined when it can't be a link: another scheme, or no plain host.
 */
export function toAddress(input: string): string | undefined {
  const typed = input.replaceAll(HIDDEN, "").trim()
  const address = /^https?:\/\//i.test(typed) ? typed : `https://${typed}`
  // The host stays as typed, so a wrong character in it isn't hidden
  const host = address.indexOf("//") + 2
  const length = address.slice(host).search(/[/?#]/)
  const path = length === -1 ? address.length : host + length
  const encoded = address.slice(0, path) + address.slice(path).replaceAll(UNSAFE, char => encodeURIComponent(char))
  return readAddressHost(encoded) === undefined ? undefined : encoded
}

/**
 * Whether the text holds something a link could be made of; false means findAddresses finds nothing.
 */
export function mayHaveAddress(text: string): boolean {
  return /https?:\/\//i.test(text)
}

/**
 * The addresses in plain text. The punctuation after one and a closing bracket it didn't open aren't part of it.
 */
export function findAddresses(text: string): AddressRange[] {
  const addresses: AddressRange[] = []
  if (!mayHaveAddress(text)) {
    return addresses
  }

  for (const match of text.matchAll(PLAIN)) {
    const start = match.index
    // Part of another word ("xhttps://")
    if (start > 0 && /[a-z\d]/i.test(text[start - 1]!)) {
      continue
    }

    const address = trimClosing(match[0])
    const host = readAddressHost(address)
    if (host !== undefined) {
      addresses.push({ start, end: start + address.length, host })
    }
  }

  return addresses
}

function trimClosing(address: string): string {
  const counts = new Map<string, number>()
  for (const char of address) {
    if ("()[]".includes(char)) {
      counts.set(char, (counts.get(char) ?? 0) + 1)
    }
  }

  let end = address.length
  for (; end > 0; end--) {
    const last = address[end - 1]!
    const opening = last === ")" ? "(" : (last === "]" ? "[" : undefined)
    if (opening) {
      const count = counts.get(last)!
      if (count <= (counts.get(opening) ?? 0)) {
        break
      }

      counts.set(last, count - 1)
    } else if (!CLOSING.test(last)) {
      break
    }
  }

  return address.slice(0, end)
}

/**
 * Whether a link's text shows nothing.
 */
export function isBlank(text: string): boolean {
  return ONLY_SPACE.test(text.replaceAll(HIDDEN, ""))
}

/**
 * The sites a text names, in order, each with the part of the text it takes. Words name none ("My shop"), but every address does, with or without a scheme. A host
 * that can't be told is empty, which fits no link.
 */
export function findNamedSites(text: string): AddressRange[] {
  // Invisible characters can't hide an address, so it is looked for without them; the places are those with them
  const hidden = [...text.matchAll(HIDDEN)]
  let passed = 0
  let removed = 0
  function placeOf(index: number) {
    while (passed < hidden.length && hidden[passed]!.index <= index + removed) {
      removed += hidden[passed]![0].length
      passed++
    }

    return index + removed
  }

  return findNamedHosts(clean(text)).map(({ start, end, host }) => ({ start: placeOf(start), end: placeOf(end - 1) + 1, host }))
}

function clean(text: string): string {
  return text.replaceAll(HIDDEN, "").replaceAll(DOTS, ".")
}

// The hosts a text names, with the part of the text each address takes. A host that can't be told is empty, which fits nothing.
function findNamedHosts(text: string): AddressRange[] {
  const hosts: AddressRange[] = []
  NAMED.lastIndex = 0
  for (let match = NAMED.exec(text); match; match = NAMED.exec(text)) {
    const start = match.index
    let end = start + match[0].length
    const scheme = /^https?:\/\//i.exec(match[0])
    const host = scheme ? readAuthority(match[0].slice(scheme[0].length)) : readBareHost(match[0])
    if (host === undefined) {
      continue
    }

    if (!scheme) {
      PORT_AND_PATH.lastIndex = end
      end += PORT_AND_PATH.exec(text)?.[0].length ?? 0
      NAMED.lastIndex = end
    }

    hosts.push({ start, end, host })
  }

  return hosts
}

// The host after a scheme; undefined when there is only the scheme, or an ellipsis after it
function readAuthority(rest: string): string | undefined {
  const hostEnd = rest.search(HOST_END)
  const authority = hostEnd === -1 ? rest : rest.slice(0, hostEnd)
  if (authority.includes("@")) {
    return ""
  }

  const host = authority.replace(/:\d*$/, "").replace(/\.+$/, "")
  return host === "" && (hostEnd === -1 || rest[hostEnd] === "\u2026") ? undefined : host
}

// A host without a scheme: "example.com", "192.168.1.2", or the start of "example.com-on"; undefined for other words and for file names
function readBareHost(word: string): string | undefined {
  if (isIpAddress(word)) {
    return word
  }

  const labels = word.split(".")
  for (let last = labels.length - 1; last > 0; last--) {
    const top = TOP_LEVEL.exec(labels[last]!)?.[0]
    if (top !== undefined) {
      return last === labels.length - 1 && FILE_TYPES.includes(top.toLowerCase()) ? undefined : [...labels.slice(0, last), top].join(".")
    }
  }

  return undefined
}

function isIpAddress(host: string): boolean {
  return /^\d{1,3}(?:\.\d{1,3}){3}$/.test(host)
}

// Compared without case and "www."
function normalize(host: string): string {
  const lower = host.toLowerCase()
  return lower.startsWith("www.") && lower.includes(".", 4) ? lower.slice(4) : lower
}

/**
 * Whether a link to the host may show the other one: the same host, or a parent of it ("example.com" for "shop.example.com").
 */
export function fitsHost(named: string, host: string): boolean {
  const name = normalize(named)
  const own = normalize(host)
  return name === own || (name.includes(".") && !isIpAddress(own) && own.endsWith(`.${name}`))
}
