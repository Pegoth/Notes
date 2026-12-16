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
 * @returns undefined when the button does nothing there.
 */
export function toggleFormat(text: string, start: number, end: number, command: FormatCommand, value?: string): FormatEdit | undefined {
  const all = findFormatPairs(text)
  const codes = all.filter(pair => pair.command === "code")
  // Where tags would be text
  const raw = all.filter(pair => pair.command === "code" || isValuePair(pair))
  if (command === "code") {
    return toggleCode(text, start, end, codes, raw)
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
 * Puts a line of its own (a slider) in place of the selection: a line break goes before it unless it starts a line, and after it unless it ends one. The caret goes after it.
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
function toggleCode(text: string, start: number, end: number, codes: readonly FormatPair[], raw: readonly FormatPair[]): FormatEdit | undefined {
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
  const lineBreak = (start === 0 || text[start - 1] === "\n") && (end === text.length || text[end] === "\n") ? "\n" : ""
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
