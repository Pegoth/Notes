import { findAddresses, isBlank, readAddressHost } from "@/utils/linkHost.ts"
import { closingTag, findFormatPairs, type FormatCommand, type FormatPair, isValuePair, openingTag } from "@/utils/textFormat.ts"

/**
 * A change to a text field: replace from…to with insert, then select selectionStart…selectionEnd.
 */
export interface FormatEdit {
  from: number
  to: number
  insert: string
  selectionStart: number
  selectionEnd: number
}

/**
 * What a format button does to the selection:
 * - When a pair of the command's tags wraps the selection exactly (just outside it, or as its first and last characters), it is removed; for a colour or a size with another value, only the opening tag changes.
 * - Otherwise the selection is wrapped in the tags; with nothing selected the caret goes between them.
 * - Code works differently, see toggleCode. Inside code the tags would be text, so a selection that starts or ends in code gets no other format.
 *   The same goes for a slider's or a calculation's tags and the text between them.
 * @param value The colour name or the size level; only for those commands.
 * @param isInline The text is a cell of a table, so code is never a block.
 * @returns undefined when the button does nothing there.
 */
export function toggleFormat(text: string, start: number, end: number, command: FormatCommand, value?: string, isInline = false): FormatEdit | undefined {
  const all = findFormatPairs(text)
  const codes = all.filter(pair => pair.command === "code")
  // Where tags would be text
  const raw = all.filter(pair => pair.command === "code" || isValuePair(pair))
  if (command === "code") {
    return toggleCode(text, start, end, codes, raw, isInline)
  }

  if (raw.some(pair => isInside(pair, start) || isInside(pair, end))) {
    return undefined
  }

  const pairs = all.filter(pair => pair.command === command)
  const around = pairs.find(pair => pair.open.end === start && pair.close.start === end) ??
    pairs.find(pair => pair.open.start === start && pair.close.end === end)

  if (around && (value === undefined || around.value === value.toLowerCase())) {
    const inner = text.slice(around.open.end, around.close.start)
    return { from: around.open.start, to: around.close.end, insert: inner, selectionStart: around.open.start, selectionEnd: around.open.start + inner.length }
  }

  if (around) {
    const tag = openingTag(command, value)
    const shift = tag.length - (around.open.end - around.open.start)
    return {
      from: around.open.start,
      to: around.open.end,
      insert: tag,
      selectionStart: start > around.open.start ? start + shift : start,
      selectionEnd: end + shift
    }
  }

  const open = openingTag(command, value)
  const selected = text.slice(start, end)
  return { from: start, to: end, insert: open + selected + closingTag(command), selectionStart: start + open.length, selectionEnd: start + open.length + selected.length }
}

/**
 * Puts a line of its own (a slider), or several (a table), in place of the selection: a line break goes before it unless it starts a line, and after it unless it ends one. The caret goes after it.
 * @returns undefined where the line would be text: a selection that starts or ends in code, or in a slider's or a calculation's tags.
 */
export function insertLine(text: string, start: number, end: number, line: string): FormatEdit | undefined {
  const raw = findFormatPairs(text).filter(pair => pair.command === "code" || isValuePair(pair))
  if (raw.some(pair => isInside(pair, start) || isInside(pair, end))) {
    return undefined
  }

  const before = start > 0 && text[start - 1] !== "\n" ? "\n" : ""
  const after = end < text.length && text[end] !== "\n" ? "\n" : ""
  const caret = start + before.length + line.length
  return { from: start, to: end, insert: before + line + after, selectionStart: caret, selectionEnd: caret }
}

/**
 * Takes whole lines away, with the line break after them, or before them at the end of the text.
 */
export function removeLines(text: string, start: number, end: number): FormatEdit {
  const to = end < text.length ? end + 1 : end
  const from = to === end && start > 0 ? start - 1 : start
  return { from, to, insert: "", selectionStart: from, selectionEnd: from }
}

// One level of indentation in a text, as checklistToText writes it
const indentUnit = "  "

/**
 * Indents or unindents the lines of the selection, as Tab and Shift+Tab do in a code editor: every line gets two spaces at its start, or loses up to two of
 * them (or a tab character). A line never joins the one before it.
 * - A selection that ends at the start of a line leaves that line alone, and empty lines between others stay empty.
 * - The selection stays on the same characters; one from a line's start still begins there.
 * @returns undefined when there is nothing to remove, or only empty lines are selected.
 */
export function indentLines(text: string, start: number, end: number, direction: "in" | "out"): FormatEdit | undefined {
  // lastIndexOf takes a negative position for 0, where a line break can be
  const from = start === 0 ? 0 : text.lastIndexOf("\n", start - 1) + 1
  const last = end > start && text[end - 1] === "\n" ? end - 1 : end
  const lineEnd = text.indexOf("\n", last)
  const lines = text.slice(from, lineEnd === -1 ? text.length : lineEnd).split("\n")

  let selectionStart = start
  let selectionEnd = end
  let offset = from
  // The end of the last line's indentation that changes: what comes after it stays as it is
  let to: number | undefined
  let insert = ""
  let unchanged = ""
  for (const line of lines) {
    const removed = direction === "out" ? /^(?:\t| {1,2})/.exec(line)?.[0].length ?? 0 : 0
    const added = direction === "in" && (line !== "" || lines.length === 1) ? indentUnit : ""
    if (removed > 0 || added !== "") {
      insert += unchanged + added
      unchanged = ""
      to = offset + removed

      // How far a position after the line's start moves: never to before that start
      const shift = (position: number) => added.length - Math.min(removed, Math.max(position - offset, 0))
      if (start > offset || (start === offset && start === end)) {
        selectionStart += shift(start)
      }
      if (end > offset || (start === offset && start === end)) {
        selectionEnd += shift(end)
      }
    }

    unchanged += line.slice(removed) + "\n"
    offset += line.length + 1
  }

  return to === undefined ? undefined : { from, to, insert, selectionStart, selectionEnd }
}

/**
 * A link in a text, with its tags.
 */
export interface LinkPlace {
  from: number
  to: number
  address: string
  // What it shows, with its format tags; undefined for a plain address
  text?: string
}

/**
 * The link that holds the whole selection, or that the caret touches.
 */
export function findLink(text: string, start: number, end: number): LinkPlace | undefined {
  const pairs = findFormatPairs(text)
  const pair = pairs.find(pair => pair.command === "link" && pair.open.start <= start && end <= pair.close.end)
  if (pair) {
    return { from: pair.open.start, to: pair.close.end, address: pair.value!, text: text.slice(pair.open.end, pair.close.start) }
  }

  // Plain addresses are links between the tags, except in code, in a link's text and in a slider's or a calculation's tags
  let position = 0
  for (const tag of [...pairs.flatMap(pair => [pair.open, pair.close]).toSorted((a, b) => a.start - b.start), { start: text.length, end: text.length }]) {
    const from = position
    position = Math.max(position, tag.end)
    if (tag.start < start || from > end || pairs.some(pair => holdsNoLink(pair) && pair.open.end <= from && tag.start <= pair.close.start)) {
      continue
    }

    const address = findAddresses(text.slice(from, tag.start)).find(address => from + address.start <= start && end <= from + address.end)
    if (address) {
      return { from: from + address.start, to: from + address.end, address: text.slice(from + address.start, from + address.end) }
    }
  }

  return undefined
}

// Whether a link can't be put into the pair's text
function holdsNoLink(pair: FormatPair) {
  return pair.command === "code" || pair.command === "link" || isValuePair(pair)
}

/**
 * Puts a link in place of the selection, or of the link that holds it. The caret goes after it.
 * @param label What it shows; the address itself when it is blank.
 * @returns undefined where it wouldn't be a link: in code, in a slider's or a calculation's tags, across the end of another link, or with a label that can't be one.
 */
export function insertLink(text: string, start: number, end: number, address: string, label: string): FormatEdit | undefined {
  const { from, to } = findLink(text, start, end) ?? { from: start, to: end }
  if (!canHoldLink(text, from, to) || readAddressHost(address) === undefined) {
    return undefined
  }

  const open = openingTag("link", address)
  const close = closingTag("link")
  // A plain address needs no tags, unless the text around it would run into it
  for (const insert of isBlank(label) ? [address, open + address + close] : [open + label + close]) {
    const link = findLink(text.slice(0, from) + insert + text.slice(to), from, from + insert.length)
    if (link?.address === address && link.from === from && link.to === from + insert.length) {
      return { from, to, insert, selectionStart: link.to, selectionEnd: link.to }
    }
  }

  return undefined
}

/**
 * Whether a link can go in place of the selection.
 */
export function canHoldLink(text: string, start: number, end: number): boolean {
  return !findFormatPairs(text).some(pair => holdsNoLink(pair) && (isInside(pair, start) || isInside(pair, end)))
}

/**
 * Takes a link's tags away and selects its text.
 */
export function removeLink({ from, to, address, text }: LinkPlace): FormatEdit {
  const insert = text ?? address
  return { from, to, insert, selectionStart: from, selectionEnd: from + insert.length }
}

// Whether the position is between a pair's first and last character
function isInside(pair: FormatPair, position: number) {
  return pair.open.start < position && position < pair.close.end
}

/**
 * The Code button:
 * - Within a code pair's text, or around the whole pair, it takes the tags away, with a block's line breaks inside its tags.
 * - Whole lines (from a line's start to a line's end, or an empty line) become a block, with the tags on lines of their own.
 * - Anything else becomes inline code. A selection that starts or ends in other code, or in a slider or a calculation, gets nothing.
 */
function toggleCode(text: string, start: number, end: number, codes: readonly FormatPair[], raw: readonly FormatPair[], isInline: boolean): FormatEdit | undefined {
  const around = codes.find(code => (code.open.end <= start && end <= code.close.start) || (code.open.start === start && code.close.end === end))
  if (around) {
    const lineBreak = around.block ? 1 : 0
    const innerStart = around.open.end + lineBreak
    const inner = text.slice(innerStart, around.close.start - lineBreak)
    const place = (position: number) => around.open.start + Math.min(Math.max(position - innerStart, 0), inner.length)
    return { from: around.open.start, to: around.close.end, insert: inner, selectionStart: place(start), selectionEnd: place(end) }
  }

  if (raw.some(pair => isInside(pair, start) || isInside(pair, end))) {
    return undefined
  }

  // A selection of whole lines may take the last line's break with it
  if (end > start && text[end - 1] === "\n" && (start === 0 || text[start - 1] === "\n")) {
    end--
  }

  const selected = text.slice(start, end)
  const open = openingTag("code")
  const lineBreak = !isInline && (start === 0 || text[start - 1] === "\n") && (end === text.length || text[end] === "\n") ? "\n" : ""
  return {
    from: start,
    to: end,
    insert: open + lineBreak + selected + lineBreak + closingTag("code"),
    selectionStart: start + open.length + lineBreak.length,
    selectionEnd: start + open.length + lineBreak.length + selected.length
  }
}

/**
 * Makes the edit in a text field as if it was typed: `execCommand` keeps it on the browser's undo stack and fires `input`, which saves it.
 * Where `execCommand` refuses, the text is set directly and `input` is fired by hand.
 */
export function applyEdit(textarea: HTMLTextAreaElement, edit: FormatEdit) {
  textarea.focus()
  textarea.setSelectionRange(edit.from, edit.to)
  // An empty insertText is not reliable; the range is never empty here, so delete removes exactly it
  const done = edit.insert === ""
    ? document.execCommand("delete")
    : document.execCommand("insertText", false, edit.insert)

  if (!done) {
    textarea.setRangeText(edit.insert, edit.from, edit.to)
    textarea.dispatchEvent(new Event("input", { bubbles: true }))
  }

  textarea.setSelectionRange(edit.selectionStart, edit.selectionEnd)
}

/**
 * The text's length after the edit.
 */
export function editedLength(text: string, edit: FormatEdit): number {
  return text.length - (edit.to - edit.from) + edit.insert.length
}
