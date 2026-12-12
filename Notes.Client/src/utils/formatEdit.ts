import { closingTag, findFormatPairs, type FormatCommand, openingTag } from "@/utils/textFormat.ts"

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
 * What a format button does to the selection (plan §3.11):
 * - When a pair of the command's tags wraps the selection exactly (just outside it, or as its first and last characters), it is removed; for a colour or a size with another value, only the opening tag changes.
 * - Otherwise the selection is wrapped in the tags; with nothing selected the caret goes between them.
 * @param value The colour name or the size level; only for those commands.
 */
export function toggleFormat(text: string, start: number, end: number, command: FormatCommand, value?: string): FormatEdit {
  const pairs = findFormatPairs(text).filter(pair => pair.command === command)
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
