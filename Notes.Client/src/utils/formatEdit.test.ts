import type { FormatCommand } from "./textFormat.ts"
import { describe, expect, it } from "vitest"
import { editedLength, type FormatEdit, insertLine, toggleFormat } from "./formatEdit.ts"

// The text after the edit, with the new selection marked by [ and ]
function apply(text: string, edit: FormatEdit): string {
  const result = text.slice(0, edit.from) + edit.insert + text.slice(edit.to)
  return `${result.slice(0, edit.selectionStart)}[${result.slice(edit.selectionStart, edit.selectionEnd)}]${result.slice(edit.selectionEnd)}`
}

// Runs toggleFormat on a text whose selection is marked by [ and ]
function toggle(marked: string, command: FormatCommand, value?: string): string | undefined {
  const start = marked.indexOf("[")
  const end = marked.indexOf("]") - 1
  const text = marked.replace("[", "").replace("]", "")
  const edit = toggleFormat(text, start, end, command, value)
  return edit && apply(text, edit)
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

  it("formats nothing that starts or ends in code", () => {
    expect(toggle("${code}a[b]c${/code}", "bold")).toBeUndefined()
    expect(toggle("[a${code}b]${/code}", "color", "red")).toBeUndefined()
    expect(toggle("[a${code}b${/code}]", "bold")).toBe("${b}[a${code}b${/code}]${/b}")
  })
})

describe("toggleFormat with code", () => {
  it("makes inline code inside a line", () => {
    expect(toggle("a [b] c", "code")).toBe("a ${code}[b]${/code} c")
    expect(toggle("ab[]", "code")).toBe("ab${code}[]${/code}")
    expect(toggle("[a]b", "code")).toBe("${code}[a]${/code}b")
  })

  it("makes a block of whole lines", () => {
    expect(toggle("x\n[a\nb]\ny", "code")).toBe("x\n${code}\n[a\nb]\n${/code}\ny")
    expect(toggle("[a]", "code")).toBe("${code}\n[a]\n${/code}")
    expect(toggle("x\n[]\ny", "code")).toBe("x\n${code}\n[]\n${/code}\ny")
  })

  it("leaves a selected line's break after the block", () => {
    expect(toggle("[a\n]b", "code")).toBe("${code}\n[a]\n${/code}\nb")
  })

  it("takes code away from inside it or around it", () => {
    expect(toggle("a ${code}b[c]d${/code} e", "code")).toBe("a b[c]d e")
    expect(toggle("a [${code}bcd${/code}] e", "code")).toBe("a [bcd] e")
    expect(toggle("x\n${code}\n[a\nb]\n${/code}\ny", "code")).toBe("x\n[a\nb]\ny")
    expect(toggle("${code}\n[]a\n${/code}", "code")).toBe("[]a")
  })

  it("does nothing across the edge of other code", () => {
    expect(toggle("[a ${code}b]${/code}", "code")).toBeUndefined()
  })
})

describe("editedLength", () => {
  it("counts the text after the edit", () => {
    const text = "abc"
    expect(editedLength(text, toggleFormat(text, 1, 2, "bold")!)).toBe(3 + "${b}${/b}".length)
    expect(editedLength("${b}x${/b}", toggleFormat("${b}x${/b}", 4, 5, "bold")!)).toBe(1)
  })
})

describe("insertLine", () => {
  const slider = "${slider:x/1/5/10}"

  it("puts the line on a line of its own, with the caret after it", () => {
    expect(insertLine("", 0, 0, slider)).toEqual({ from: 0, to: 0, insert: slider, selectionStart: slider.length, selectionEnd: slider.length })
    expect(insertLine("ab", 1, 1, slider)?.insert).toBe(`\n${slider}\n`)
    expect(insertLine("a\nb", 2, 2, slider)?.insert).toBe(`${slider}\n`)
    expect(insertLine("a\nb", 1, 1, slider)?.insert).toBe(`\n${slider}`)
    expect(insertLine("ab", 1, 1, slider)?.selectionStart).toBe(1 + 1 + slider.length)
  })

  it("takes the selection's place", () => {
    expect(insertLine("a Servings b", 2, 10, slider)).toMatchObject({ from: 2, to: 10, insert: `\n${slider}\n` })
  })

  it("puts nothing where it would be text", () => {
    expect(insertLine("${code}ab${/code}", 8, 8, slider)).toBeUndefined()
    expect(insertLine("${calc:1+2}", 3, 3, slider)).toBeUndefined()
    expect(insertLine("${slider:x/1/5/10}label${/slider}", 20, 20, slider)).toBeUndefined()
    expect(insertLine("${code}ab${/code}", 0, 0, slider)).toBeDefined()
  })
})
