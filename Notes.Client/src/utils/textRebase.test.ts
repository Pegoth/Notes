import { describe, expect, it } from "vitest"
import { rebaseEdit, rebaseSelection } from "./textRebase.ts"

/**
 * Texts with their selection written in them: "|" is a caret, "[" and "]" are the ends of a selection.
 */
function parse(marked: string) {
  const text = marked.replaceAll(/[[\]|]/g, "")
  const caret = marked.indexOf("|")
  return caret === -1 ? { text, start: marked.indexOf("["), end: marked.indexOf("]") - 1 } : { text, start: caret, end: caret }
}

function mark(text: string, { start, end }: { start: number, end: number }) {
  return start === end ? `${text.slice(0, start)}|${text.slice(start)}` : `${text.slice(0, start)}[${text.slice(start, end)}]${text.slice(end)}`
}

describe("rebaseSelection", () => {
  it.each([
    // [what, older text, newer text with the expected place]
    ["nothing changed", "one\ntw|o", "one\ntw|o"],
    ["a line above", "one\ntw|o", "zero\none\ntw|o"],
    ["a line below", "one\ntw|o", "one\ntw|o\nthree"],
    ["a line at the caret's line start", "one\n|two", "one\nnew\n|two"],
    ["a line above the first", "|one", "zero\n|one"],
    ["a line above that starts like the caret's", "foo\nba|r", "foo\nbaz\nba|r"],
    ["a line below, with the caret at the end", "one\ntwo|", "one\ntwo|\nthree"],
    ["more in the last, empty line", "one\n|", "one\n|two"],
    ["a line above removed", "one\ntwo\nth|ree", "one\nth|ree"],
    ["the caret's line removed", "one\ntw|o\nthree", "one\n|three"],
    ["everything removed", "one\ntw|o", "|"],
    ["a first text", "|", "|one"],
    ["a word before it in the line", "buy milk an|d bread", "buy cold milk an|d bread"],
    ["a word after it in the line", "buy mi|lk", "buy mi|lk and bread"],
    ["its own word replaced", "buy mi|lk now", "buy juice| now"],
    ["its own word grown", "buy mil|k", "buy mil|kshake"],
    ["changes above and in its line", "one\ntwo x|yz", "zero\n1\ntwo big x|yz"],
    ["a selected word", "buy [milk] now", "please buy [milk] now"],
    ["text added at both ends of a selection", "a [bc] d", "a x [bc] y d"],
    ["a line below selected lines", "[one\n]two", "[one\n]new\ntwo"],
    ["text inside a selection", "[one two]", "[one and two]"],
    ["a selection removed", "one [two] three", "one | three"],
    ["an emoji before it", "a 😀 b|", "a 😀😁 b|"],
    ["an emoji replaced by one that shares its first half", "😀|", "😁|"]
  ])("keeps its place: %s", (_, older, newer) => {
    const { text, start, end } = parse(older)
    const { text: current } = parse(newer)
    expect(mark(current, rebaseSelection(text, current, start, end))).toBe(newer)
  })
})

describe("rebaseEdit", () => {
  it.each([
    // [what, text, edited here, changed elsewhere, both]
    ["nothing elsewhere", "one", "one!", "one", "one!"],
    ["typing below a new line", "one\ntwo", "one\ntwo!", "zero\none\ntwo", "zero\none\ntwo!"],
    ["typing above a new line", "one\ntwo", "one!\ntwo", "one\ntwo\nthree", "one!\ntwo\nthree"],
    ["typing next to a changed line", "one\ntwo", "one\ntwo!", "ONE\ntwo", "ONE\ntwo!"],
    ["typing in a line that got more", "buy milk", "buy milk!", "buy milk\nbread", "buy milk!\nbread"],
    ["typing in the same line", "buy milk", "buy 2 milk", "buy milk and bread", "buy 2 milk and bread"],
    ["typing in a replaced word", "milk", "milks", "juice", "juices"],
    ["a new line at the end on both sides", "a", "a\nhere", "a\nthere", "a\nhere\nthere"],
    ["deleting a character", "one\ntwo", "one\ntw", "zero\none\ntwo", "zero\none\ntw"],
    ["deleting a word among words that start alike", "one two three", "one three", "one two three four", "one three four"],
    ["deleting a line", "a\nb\nc", "a\nc", "a\nb\nc\nd", "a\nc\nd"],
    ["deleting around something new", "a\nb\nc\nd", "a\nd", "a\nb\nnew\nc\nd", "a\nnew\nd"],
    ["deleting what was replaced", "x\nfoo\nbaz", "x\nbaz", "x\nbar\nbaz", "x\nbar\nbaz"],
    ["deleting a word that was replaced, with the space after it", "one two three", "one three", "one 2 three", "one 2 three"],
    ["deleting a word that was replaced, with the space before it", "one two three", "one three", "one 2 three", "one 2 three"],
    ["deleting a line that is gone already", "a\nb\nc", "a\nc", "a\nc", "a\nc"],
    ["deleting all, with something new", "a\nb", "", "a\nb\nc", "\nc"],
    ["replacing a word", "buy milk now", "buy bread now", "please buy milk now", "please buy bread now"],
    ["replacing all", "one", "two", "one\nthree", "two\nthree"],
    ["joining lines below a changed one", "foo\nbar", "foobar", "fox\nbar", "foxbar"],
    ["the first text on both sides", "", "here", "there", "herethere"],
    ["replacing an emoji that shares a half", "😀", "😁", "😀 x", "😁 x"],
    ["typing after an emoji that was replaced", "😀", "😀!", "😁", "😁!"]
  ])("keeps both: %s", (_, before, after, current, expected) => {
    expect(rebaseEdit(before, after, current)).toBe(expected)
  })

  it("never loses or breaks what the other side wrote", () => {
    // Deterministic noise: words and lines from a small set, so there are many equal ones
    let seed = 7
    const random = (n: number) => {
      seed = (seed * 48_271) % 2_147_483_647
      return seed % n
    }
    const pieces = ["a", "b", " ", "\n", "foo", "bar", "😀", "😁", ", "]
    const make = (n: number) => Array.from({ length: random(n) }, () => pieces[random(pieces.length)]).join("")
    const change = (text: string, inserted: string) => {
      const points = [...text]
      const start = random(points.length + 1)
      return [...points.slice(0, start), inserted, ...points.slice(start + random(5))].join("")
    }

    for (let i = 0; i < 3000; i++) {
      const before = make(14)
      const after = change(before, make(4))
      // Marks nothing else has, so they can be followed
      const current = change(before, "<Ω>")
      const result = rebaseEdit(before, after, current)
      expect(result, JSON.stringify({ before, after, current })).toContain("<Ω>")
      expect(result.isWellFormed()).toBe(true)
      expect(rebaseEdit(before, after, before)).toBe(after)
      expect(rebaseEdit(before, before, current)).toBe(current)
    }
  })

  it("is fast with long texts", () => {
    const line = "The quick brown fox jumps over the lazy dog.\n"
    const long = line.repeat(2200)
    const blank = "\n".repeat(99_000)
    const start = performance.now()
    expect(rebaseEdit(long, `${long}!`, `x\n${long.slice(0, 50_000)}y${long.slice(50_000)}`)).toHaveLength(long.length + 4)
    expect(rebaseEdit(blank, `${blank}!`, `x${blank}`)).toBe(`x${blank}!`)
    expect(rebaseEdit(long, `${long}!`, long.toUpperCase())).toHaveLength(long.length + 1)
    expect(performance.now() - start).toBeLessThan(1000)
  })
})
