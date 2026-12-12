import type { FormatCommand } from "./textFormat.ts"
import { describe, expect, it } from "vitest"
import { editedLength, type FormatEdit, toggleFormat } from "./formatEdit.ts"

// The text after the edit, with the new selection marked by [ and ]
function apply(text: string, edit: FormatEdit): string {
  const result = text.slice(0, edit.from) + edit.insert + text.slice(edit.to)
  return `${result.slice(0, edit.selectionStart)}[${result.slice(edit.selectionStart, edit.selectionEnd)}]${result.slice(edit.selectionEnd)}`
}

// Runs toggleFormat on a text whose selection is marked by [ and ]
function toggle(marked: string, command: FormatCommand, value?: string): string {
  const start = marked.indexOf("[")
  const end = marked.indexOf("]") - 1
  const text = marked.replace("[", "").replace("]", "")
  return apply(text, toggleFormat(text, start, end, command, value))
}

describe("toggleFormat", () => {
  it("wraps the selection", () => {
    expect(toggle("a [bc] d", "bold")).toBe("a ${b}[bc]${/b} d")
    expect(toggle("[x]", "color", "red")).toBe("${c:red}[x]${/c}")
    expect(toggle("[x]", "size", "2")).toBe("${s:2}[x]${/s}")
    expect(toggle("H[2]O", "subscript")).toBe("H${sub}[2]${/sub}O")
  })

  it("puts the caret between the tags when nothing is selected", () => {
    expect(toggle("ab[]c", "italic")).toBe("ab${i}[]${/i}c")
  })

  it("removes the tags just outside the selection", () => {
    expect(toggle("a ${b}[bc]${/b} d", "bold")).toBe("a [bc] d")
    expect(toggle("${bold}[x]${/b}", "bold")).toBe("[x]")
    expect(toggle("${b}[]${/b}", "bold")).toBe("[]")
  })

  it("removes the tags at the edges of the selection", () => {
    expect(toggle("a [${u}bc${/u}] d", "underline")).toBe("a [bc] d")
  })

  it("only removes tags that pair with each other", () => {
    expect(toggle("[${b}a${/b} ${b}b${/b}]", "bold")).toBe("${b}[${b}a${/b} ${b}b${/b}]${/b}")
    expect(toggle("${i}[x]${/b}", "bold")).toBe("${i}${b}[x]${/b}${/b}")
  })

  it("removes a colour or size only for the same value, in any case", () => {
    expect(toggle("${c:Red}[x]${/c}", "color", "red")).toBe("[x]")
    expect(toggle("${s:2}[x]${/s}", "size", "2")).toBe("[x]")
  })

  it("changes only the opening tag for another colour or size", () => {
    expect(toggle("${c:red}[x]${/c}", "color", "blue")).toBe("${c:blue}[x]${/c}")
    expect(toggle("[${color=red}x${/c}]", "color", "green")).toBe("[${c:green}x${/c}]")
    expect(toggle("${s:4}[x]${/s}", "size", "0")).toBe("${s:0}[x]${/s}")
  })

  it("leaves other commands' tags alone", () => {
    expect(toggle("${i}[x]${/i}", "bold")).toBe("${i}${b}[x]${/b}${/i}")
  })
})

describe("editedLength", () => {
  it("counts the text after the edit", () => {
    const text = "abc"
    expect(editedLength(text, toggleFormat(text, 1, 2, "bold"))).toBe(3 + "${b}${/b}".length)
    expect(editedLength("${b}x${/b}", toggleFormat("${b}x${/b}", 4, 5, "bold"))).toBe(1)
  })
})
