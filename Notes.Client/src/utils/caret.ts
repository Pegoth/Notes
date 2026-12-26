import { scrollParent } from "@/utils/scrollParent.ts"
import { rebaseSelection } from "@/utils/textRebase.ts"

// The styles that decide where a textarea's text wraps (the mirror's box is set separately)
const copiedProperties = [
  "font-family",
  "font-size",
  "font-style",
  "font-variant",
  "font-weight",
  "letter-spacing",
  "line-height",
  "overflow-wrap",
  "padding-bottom",
  "padding-left",
  "padding-right",
  "padding-top",
  "tab-size",
  "text-indent",
  "text-transform",
  "word-break",
  "word-spacing"
]

/**
 * Whether a textarea's caret is on its first or last line, counting the lines its text wraps into. False while text is selected.
 */
export function isCaretOnEdgeLine(textarea: HTMLTextAreaElement, edge: "first" | "last"): boolean {
  if (textarea.selectionStart !== textarea.selectionEnd) {
    return false
  }

  const { line, lines, lineHeight } = measureCaret(textarea)
  return lineHeight === 0 || (edge === "first" ? line <= 0 : line >= lines - 1)
}

/**
 * Keeps the caret where it is while the note's texts change around it: the focus and the selection of the text field that has them, and its place on the screen.
 * Any other control keeps only the focus, like the checkbox of an entry that moves: without it, the next Tab would start at the top of the dialog.
 * @returns Puts them back; call it once the change is rendered.
 */
export function holdCaret(container: HTMLElement): () => void {
  const field = document.activeElement
  if (!(field instanceof HTMLElement) || !container.contains(field)) {
    return () => {}
  }

  if (!(field instanceof HTMLTextAreaElement || (field instanceof HTMLInputElement && field.type === "text"))) {
    return () => {
      if (field.isConnected && document.activeElement === document.body) {
        field.focus({ preventScroll: true })
      }
    }
  }

  const { value, selectionStart, selectionEnd, selectionDirection } = field
  const scroller = scrollParent(field)
  const { top, bottom } = caretBox(field)
  const view = scroller?.getBoundingClientRect()
  // Someone who scrolled away from the caret keeps what they see instead
  const isInView = view !== undefined && bottom > view.top && top < view.bottom

  return () => {
    // Its checklist entry is gone
    if (!field.isConnected) {
      return
    }

    // A field that moved in the page has lost the focus
    const hasMoved = document.activeElement !== field
    if (hasMoved) {
      field.focus({ preventScroll: true })
    }

    if (hasMoved || field.value !== value) {
      const { start, end } = rebaseSelection(value, field.value, selectionStart ?? 0, selectionEnd ?? 0)
      field.setSelectionRange(start, end, selectionDirection ?? undefined)
    }

    if (scroller && isInView) {
      scroller.scrollTop += caretBox(field).top - top
    }
  }
}

// The line of the caret on the screen; of a selection, that of its start
function caretBox(field: HTMLTextAreaElement | HTMLInputElement): { top: number, bottom: number } {
  const box = field.getBoundingClientRect()
  if (field instanceof HTMLInputElement) {
    return box
  }

  const { line, lineHeight, paddingTop } = measureCaret(field)
  const top = box.top + paddingTop + line * lineHeight
  return { top, bottom: top + lineHeight }
}

/**
 * The line a textarea's caret (or the start of its selection) is on, and how many there are, counting the lines its text wraps into.
 */
function measureCaret(textarea: HTMLTextAreaElement): { line: number, lines: number, lineHeight: number, paddingTop: number } {
  const { value, selectionStart } = textarea

  // A copy of the textarea's text with a marker at the caret, laid out the same way
  const style = getComputedStyle(textarea)
  const mirror = document.createElement("div")
  for (const property of copiedProperties) {
    mirror.style.setProperty(property, style.getPropertyValue(property))
  }

  Object.assign(mirror.style, {
    position: "absolute",
    top: "0",
    left: "-10000px",
    visibility: "hidden",
    whiteSpace: "pre-wrap",
    border: "0",
    width: `${textarea.clientWidth}px`
  })
  mirror.style.setProperty("box-sizing", "border-box")

  const marker = document.createElement("span")
  // Zero-width spaces: the marker has a line box, and so does an empty last line
  marker.textContent = "\u200B"
  mirror.append(value.slice(0, selectionStart), marker, `${value.slice(selectionStart)}\u200B`)
  document.body.append(mirror)

  try {
    const lineHeight = Number.parseFloat(style.lineHeight)
    const paddingTop = Number.parseFloat(style.paddingTop)
    const paddingBottom = Number.parseFloat(style.paddingBottom)
    if (!Number.isFinite(lineHeight) || lineHeight <= 0) {
      return { line: 0, lines: 1, lineHeight: 0, paddingTop }
    }

    return {
      line: Math.round((marker.offsetTop - paddingTop) / lineHeight),
      lines: Math.round((mirror.scrollHeight - paddingTop - paddingBottom) / lineHeight),
      lineHeight,
      paddingTop
    }
  } finally {
    mirror.remove()
  }
}
