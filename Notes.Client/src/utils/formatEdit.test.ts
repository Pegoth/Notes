import type { FormatCommand } from "./textFormat.ts"
import { describe, expect, it } from "vitest"
import { canHoldLink, editedLength, findLink, type FormatEdit, indentLines, insertLine, insertLink, removeLink, toggleFormat } from "./formatEdit.ts"
import { toAddress } from "./linkHost.ts"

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

// The place of the selection marked by [ and ], and the text without the marks
function unmark(marked: string) {
  return { start: marked.indexOf("["), end: marked.indexOf("]") - 1, text: marked.replace("[", "").replace("]", "") }
}

describe("indentLines", () => {
  function indent(marked: string, direction: "in" | "out") {
    const { start, end, text } = unmark(marked)
    const edit = indentLines(text, start, end, direction)
    return edit && apply(text, edit)
  }

  it("puts two spaces at the start of the caret's line", () => {
    expect(indent("a\nb[]c\nd", "in")).toBe("a\n  b[]c\nd")
    expect(indent("a\n[]bc", "in")).toBe("a\n  []bc")
    expect(indent("a\nbc[]\nd", "in")).toBe("a\n  bc[]\nd")
    expect(indent("  a[]", "in")).toBe("    a[]")
    expect(indent("[]", "in")).toBe("  []")
    expect(indent("a\n[]\nb", "in")).toBe("a\n  []\nb")
    expect(indent("[]\na", "in")).toBe("  []\na")
  })

  it("takes up to two spaces, or a tab, from the start of the caret's line", () => {
    expect(indent("a\n    b[]c\nd", "out")).toBe("a\n  b[]c\nd")
    expect(indent("a\n b[]c", "out")).toBe("a\nb[]c")
    expect(indent("\t\tab[]", "out")).toBe("\tab[]")
  })

  it("never joins a line to the one before it", () => {
    expect(indent("a\n[]b", "out")).toBeUndefined()
    expect(indent("a  \nb[]", "out")).toBeUndefined()
    expect(indent("a\n[]\nb", "out")).toBeUndefined()
    expect(indent("a\n  []b", "out")).toBe("a\n[]b")
    expect(indent("a\n []  b", "out")).toBe("a\n[] b")
    expect(indent("a\n[]  b", "out")).toBe("a\n[]b")
  })

  it("moves every line of the selection", () => {
    expect(indent("a[b\nc\nd]e\nf", "in")).toBe("  a[b\n  c\n  d]e\nf")
    expect(indent("  a[b\n    c\nd]e\n  f", "out")).toBe("a[b\n  c\nd]e\n  f")
    expect(indent("a[b]c", "in")).toBe("  a[b]c")
  })

  it("keeps a selection that starts at a line's start there", () => {
    expect(indent("[a\nb]", "in")).toBe("[  a\n  b]")
    expect(indent("[  a\n  b]", "out")).toBe("[a\nb]")
    expect(indent("  a\n [ b\n  c]", "out")).toBe("  a\n[b\nc]")
  })

  it("leaves the line alone that a selection only reaches", () => {
    expect(indent("[a\nb\n]c", "in")).toBe("[  a\n  b\n]c")
    expect(indent("[  a\n]  b", "out")).toBe("[a\n]  b")
  })

  it("leaves empty lines between others empty", () => {
    expect(indent("[a\n\nb]", "in")).toBe("[  a\n\n  b]")
    expect(indent("[\n\n]", "in")).toBeUndefined()
  })

  it("replaces no more than it has to", () => {
    expect(indentLines("a\nbcd\ne", 3, 3, "in")).toEqual({ from: 2, to: 2, insert: "  ", selectionStart: 5, selectionEnd: 5 })
    expect(indentLines("a\n  bcd\ne", 5, 5, "out")).toEqual({ from: 2, to: 4, insert: "", selectionStart: 3, selectionEnd: 3 })
  })
})

describe("findLink", () => {
  function find(marked: string) {
    const { text, start, end } = unmark(marked)
    return findLink(text, start, end)
  }

  it("finds the link pair around the caret or the selection", () => {
    const link = { from: 2, to: 27, address: "https://a.hu", text: "bcd" }
    expect(find("a ${l:https://a.hu}b[]cd${/l} e")).toEqual(link)
    expect(find("a ${l:https://a.hu}[bcd]${/l} e")).toEqual(link)
    expect(find("a []${l:https://a.hu}bcd${/l} e")).toEqual(link)
    expect(find("a [${l:https://a.hu}bcd${/l}] e")).toEqual(link)
    expect(find("[]a ${l:https://a.hu}bcd${/l} e")).toBeUndefined()
    expect(find("[a ${l:https://a.hu}b]cd${/l} e")).toBeUndefined()
  })

  it("finds a plain address", () => {
    expect(find("a https://a[].hu, b")).toEqual({ from: 2, to: 14, address: "https://a.hu" })
    expect(find("a https://a.hu[], b")).toEqual({ from: 2, to: 14, address: "https://a.hu" })
    expect(find("a https://a.hu,[] b")).toBeUndefined()
    expect(find("${b}https://a[].hu${/b}")).toEqual({ from: 4, to: 16, address: "https://a.hu" })
    expect(find("x${b}y${/b} https://a[].hu${i}z${/i}")).toEqual({ from: 12, to: 24, address: "https://a.hu" })
  })

  it("finds nothing in code and in a slider's tags", () => {
    expect(find("${code}https://a[].hu${/code}")).toBeUndefined()
    expect(find("${slider:x/1/2/3}https://a[].hu${/slider}")).toBeUndefined()
  })
})

describe("insertLink", () => {
  function insert(marked: string, address: string, label: string) {
    const { text, start, end } = unmark(marked)
    const result = insertLink(text, start, end, address, label)
    return result && apply(text, result)
  }

  it("puts a link in place of the selection", () => {
    expect(insert("a [b] c", "https://a.hu", "x")).toBe("a ${l:https://a.hu}x${/l}[] c")
    expect(insert("a [] c", "https://a.hu", "${b}x${/b} y")).toBe("a ${l:https://a.hu}${b}x${/b} y${/l}[] c")
  })

  it("needs no tags for a plain address", () => {
    expect(insert("a []", "https://a.hu", " ")).toBe("a https://a.hu[]")
    expect(insert("a[]", "https://a.hu", "")).toBe("a${l:https://a.hu}https://a.hu${/l}[]")
    expect(insert("[]b", "https://a.hu", "")).toBe("${l:https://a.hu}https://a.hu${/l}[]b")
    expect(insert("[]", "https://a.hu/x.", "")).toBe("${l:https://a.hu/x.}https://a.hu/x.${/l}[]")
  })

  it("replaces the link around the selection", () => {
    expect(insert("a ${link:https://a.hu}b[]c${/l} d", "https://b.hu", "x")).toBe("a ${l:https://b.hu}x${/l}[] d")
    expect(insert("a https://a[].hu d", "https://a.hu", "x")).toBe("a ${l:https://a.hu}x${/l}[] d")
  })

  it("does nothing where it wouldn't be a link", () => {
    expect(insert("${code}a[]b${/code}", "https://a.hu", "x")).toBeUndefined()
    expect(insert("${calc:1}a[]b${/calc}", "https://a.hu", "x")).toBeUndefined()
    expect(insert("[a ${l:https://a.hu}b]c${/l}", "https://a.hu", "x")).toBeUndefined()
    expect(insert("[]", "javascript:alert(1)", "x")).toBeUndefined()
    expect(insert("[]", "https://a.hu", "${calc:1}")).toBeUndefined()
    expect(insert("[]", "https://a.hu", "a${/l}b")).toBeUndefined()
    expect(canHoldLink("a", 0, 1)).toBe(true)
  })
})

describe("removeLink", () => {
  it("leaves the text, with its formats", () => {
    const text = "a ${l:https://a.hu}${b}b${/b}${/l} c"
    expect(apply(text, removeLink(findLink(text, 20, 20)!))).toBe("a [${b}b${/b}] c")
  })
})

describe("toAddress", () => {
  it.each([
    ["https://a.hu/x", "https://a.hu/x"],
    [" a.hu ", "https://a.hu"],
    ["localhost:9853/x", "https://localhost:9853/x"],
    ["HTTP://a.hu", "HTTP://a.hu"],
    ["a.hu/x y{z}\\", "https://a.hu/x%20y%7Bz%7D%5C"],
    ["a.hu/\u200Bx", "https://a.hu/x"],
    ["", undefined],
    ["https://", undefined],
    ["a b", undefined],
    ["javascript:alert(1)", undefined],
    ["mailto:me@a.hu", undefined],
    ["ftp://a.hu", undefined],
    ["https://bank.com@evil.com", undefined]
  ])("%j", (input, expected) => {
    expect(toAddress(input)).toBe(expected)
  })
})
