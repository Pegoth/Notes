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
  const { value, selectionStart, selectionEnd } = textarea
  if (selectionStart !== selectionEnd) {
    return false
  }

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
      return true
    }

    const caretLine = Math.round((marker.offsetTop - paddingTop) / lineHeight)
    if (edge === "first") {
      return caretLine <= 0
    }

    const lines = Math.round((mirror.scrollHeight - paddingTop - paddingBottom) / lineHeight)
    return caretLine >= lines - 1
  } finally {
    mirror.remove()
  }
}
