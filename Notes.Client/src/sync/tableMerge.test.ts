import type { ChecklistItemData } from "@/models/api.ts"
import { describe, expect, it } from "vitest"
import { mergeChecklist } from "@/sync/checklistMerge.ts"
import { mergeText } from "@/sync/textMerge.ts"
import { findTables } from "@/utils/textFormat.ts"

const table = (...lines: string[]) => ["${table}", ...lines, "${/table}"].join("\n")
const head = ["Item|Qty|Done", "---"]
const milk = "Milk|2|[ ]"
const bread = "Bread|1|[ ]"
const eggs = "Eggs|10|[ ]"
const base = table(...head, milk, bread, eggs)

describe("mergeText with tick boxes", () => {
  it.each([
    ["boxes of neighbouring lines", "[ ] a\n[ ] b", "[x] a\n[ ] b", "[ ] a\n[x] b", "[x] a\n[x] b"],
    ["two boxes of a line", "[ ] a [ ] b", "[x] a [ ] b", "[ ] a [x] b", "[x] a [x] b"],
    ["a box and the text beside it", "[ ] a", "[x] a", "[ ] abc", "[x] abc"],
    ["a box and the text beside it, the other way round", "[ ] a", "[ ] abc", "[x] a", "[x] abc"],
    ["a box unticked here and one ticked there", "[x] a\n[ ] b", "[ ] a\n[ ] b", "[x] a\n[x] b", "[ ] a\n[x] b"],
    ["the same box ticked on both sides and a line added", "[ ] a\n[ ] b", "[x] a\n[ ] b\nc", "[x] a\n[x] b", "[x] a\n[x] b\nc"],
    ["a box and a line added after it", "[ ] a", "[x] a", "[ ] a\n[ ] b", "[x] a\n[ ] b"],
    ["a box and another line deleted", "[ ] a\nb", "[x] a\nb", "[ ] a", "[x] a"],
    ["a capital X, which stays as typed", "[X] a\n[ ] b", "[X] a\n[x] b", "[X] abc\n[ ] b", "[X] abc\n[x] b"]
  ])("merges %s", (_, before, local, server, expected) => {
    expect(mergeText(before, local, server)).toBe(expected)
  })

  it.each([
    ["a ticked line deleted on the other side", "[ ] a\nb", "[x] a\nb", "b"],
    ["both texts beside a box changed", "[ ] a", "[x] b", "[ ] c"],
    ["a box added in a line whose box was ticked", "[ ] a", "[x] a", "[ ] a [ ]"],
    ["neighbouring lines without boxes", "[ ] a\nb\nc", "[ ] a\nB\nc", "[ ] a\nb\nC"]
  ])("can't merge %s", (_, before, local, server) => {
    expect(mergeText(before, local, server)).toBeUndefined()
  })
})

describe("mergeText with tables", () => {
  it.each([
    ["cells of neighbouring rows", table(...head, "Milk|3|[ ]", bread, eggs), table(...head, milk, "Bread|5|[ ]", eggs), table(...head, "Milk|3|[ ]", "Bread|5|[ ]", eggs)],
    ["cells of the same row", table(...head, "Milk|3|[ ]", bread, eggs), table(...head, "Oat milk|2|[x]", bread, eggs), table(...head, "Oat milk|3|[x]", bread, eggs)],
    ["rows added at the same place, the server's first", table(...head, milk, bread, eggs, "Here|1|"), table(...head, milk, bread, eggs, "There|1|"), table(...head, milk, bread, eggs, "There|1|", "Here|1|")],
    ["the same row added on both sides", table(...head, milk, bread, eggs, "New|1|"), table(...head, "Milk|4|[ ]", bread, eggs, "New|1|"), table(...head, "Milk|4|[ ]", bread, eggs, "New|1|")],
    ["a row deleted here and another one changed there", table(...head, bread, eggs), table(...head, milk, "Bread|5|[ ]", eggs), table(...head, "Bread|5|[ ]", eggs)],
    ["a row deleted here that was changed there: it stays", table(...head, milk, eggs), table(...head, milk, "Bread|5|[ ]", eggs), table(...head, milk, "Bread|5|[ ]", eggs)],
    ["a row changed here that was deleted there: it stays", table(...head, milk, "Bread|5|[ ]", eggs), table(...head, milk, eggs), table(...head, milk, "Bread|5|[ ]", eggs)],
    ["a row deleted here that was ticked there: it stays", table(...head, milk, eggs), table(...head, milk, "Bread|1|[x]", eggs), table(...head, milk, "Bread|1|[x]", eggs)],
    ["a row moved here and changed there", table(...head, eggs, milk, bread), table(...head, milk, bread, "Eggs|12|[ ]"), table(...head, "Eggs|12|[ ]", milk, bread)],
    ["a row moved there and ticked here", table(...head, milk, bread, "Eggs|10|[x]"), table(...head, eggs, milk, bread), table(...head, "Eggs|10|[x]", milk, bread)],
    ["the header and a cell", table("Name|Qty|Done", "---", milk, bread, eggs), table(...head, "Milk|3|[ ]", bread, eggs), table("Name|Qty|Done", "---", "Milk|3|[ ]", bread, eggs)],
    ["the options and a cell", base.replace("${table}", "${table:rows}"), table(...head, "Milk|3|[ ]", bread, eggs).replace("${table}", "${table:fit/sortable}"), table(...head, "Milk|3|[ ]", bread, eggs).replace("${table}", "${table:rows/fit/sortable}")],
    ["the alignment of different columns", base.replace("---", "---|---:"), base.replace("---", "---|---|:---:"), base.replace("---", "--- | ---: | :---:")],
    ["a line across here and a cell there", table(...head, milk, bread, "---", eggs), table(...head, milk, bread, "Eggs|12|[ ]"), table(...head, milk, bread, "---", "Eggs|12|[ ]")]
  ])("merges %s", (_, local, server, expected) => {
    expect(mergeText(base, local, server)).toBe(expected)
  })

  it.each([
    ["the same cell changed differently", table(...head, "Milk|3|[ ]", bread, eggs), table(...head, "Milk|4|[ ]", bread, eggs)],
    ["a column added on one side", table("Item|Qty|Done|Shop", "---", `${milk}|A`, `${bread}|B`, `${eggs}|C`), table(...head, "Milk|4|[ ]", bread, eggs)],
    ["columns moved on one side", table("Qty|Item|Done", "---", "2|Milk|[ ]", "1|Bread|[ ]", "10|Eggs|[ ]"), table(...head, "Milk|4|[ ]", bread, eggs)],
    ["a table deleted on one side", "", table(...head, "Milk|4|[ ]", bread, eggs)]
  ])("can't merge %s", (_, local, server) => {
    expect(mergeText(base, local, server)).toBeUndefined()
  })

  it("merges tables and the text around them on their own", () => {
    const text = (before: string, first: string, between: string, second: string, after: string) => [before, first, between, second, after].join("\n")
    const other = table("a|b", "c|d")
    expect(mergeText(text("A", base, "B", other, "C"), text("A2", base, "B", table("a|b", "c|D"), "C"), text("A", base.replace("|2|", "|3|"), "B", table("a|B", "c|d"), "C")))
      .toBe(text("A2", base.replace("|2|", "|3|"), "B", table("a|B", "c|D"), "C"))
  })

  it("finds the same table when the other side added one above", () => {
    const local = `${table("new|x")}\n${base.replace("|2|", "|3|")}`
    expect(mergeText(base, local, base.replace("|1|", "|4|"))).toBe(`${table("new|x")}\n${base.replace("|2|", "|3|").replace("|1|", "|4|")}`)
  })

  it("keeps the spaces of a row that is lined up", () => {
    const lined = (first: string, second: string) => table("Item  | Qty", "---", `Milk  | ${first}`, `Bread | ${second}`)
    expect(mergeText(lined("1", "1"), lined("2", "1"), lined("1", "3"))).toBe(lined("2", "3"))
  })

  it("merges a header column with the cells, whichever side turned it on or off", () => {
    const [plain, column] = [table("a|b|c", "d||f"), table("a||b|c", "d|e|f")]
    expect(mergeText(plain, table("a || b | c", "d| |f"), table("a|b|C", "d|e|f"))).toBe(table("a||b|C", "d|e|f"))
    expect(mergeText(column, table("a|b|c", "d|e|f"), table("a||b|c", "d|e|f", "g||h|i"))).toBe(table("a|b|c", "d|e|f", "g|h|i"))
    // The row that becomes the first one has the header column's line too
    expect(mergeText(table("a||b", "c|d", "e|f"), table("c||d", "e|f"), table("a||b", "c|d", "e|F"))).toBe(table("c||d", "e|F"))
  })

  it("merges a line that was added where the other side made a table", () => {
    expect(mergeText("a|b\nc|d\ne|f\ng|h", table("a|b", "c|d", "e|f", "g|h"), "a|b\nc|d\nx|y\ne|f\ng|h")).toBe(table("a|b", "c|d", "x|y", "e|f", "g|h"))
  })

  it("never loses a row or a cell", () => {
    // A small generator with a fixed start, so a failure can be repeated
    let state = 12_345
    const random = (below: number) => (state = (state * 48_271) % 2_147_483_647) % below
    let merges = 0
    for (let round = 0; round < 4000; round++) {
      const rows = Array.from({ length: 2 + random(6) }, (_, row) => Array.from({ length: 3 }, (_, column) => column === 2 ? "[ ]" : `r${row}c${column}`))
      const write = (rows: string[][]) => table("A|B|C", "---", ...rows.map(row => row.join("|")))
      const change = (side: string) => {
        const changed = rows.map(row => [...row])
        const news: string[] = []
        for (let count = 1 + random(3); count > 0; count--) {
          const row = random(changed.length)
          const kind = random(4)
          if (kind === 0) {
            news.push(`${side}${round}n${count}`)
            changed.splice(row, 0, [news.at(-1)!, "x", "[ ]"])
          } else if (kind === 1) {
            changed[row]![2] = "[x]"
          } else if (kind === 2 && changed[row]![0]!.startsWith("r")) {
            news.push(`${side}${round}e${count}`)
            changed[row]![1] = news.at(-1)!
          } else if (kind === 3 && changed.length > 1 && changed[row]![0]!.startsWith("r") && changed[row]![1]!.startsWith("r")) {
            changed.splice(row, 1)
          }
        }

        const text = write(changed)
        return { text, news: news.filter(text => write(changed).includes(text)) }
      }

      const [local, server] = [change("L"), change("S")]
      const merged = mergeText(write(rows), local.text, server.text)
      if (merged === undefined) {
        continue
      }

      merges++
      for (const text of [...local.news, ...server.news]) {
        expect(merged, JSON.stringify([write(rows), local.text, server.text])).toContain(text)
      }

      expect(findTables(merged)).toHaveLength(1)
      expect(merged.split("\n").every(line => line.length > 0)).toBe(true)
    }

    // Most of them merge: only the same cell changed on both sides is a conflict
    expect(merges).toBeGreaterThan(3000)
  })

  it("gives up in time on tables that changed as a whole", () => {
    const rows = (side: string) => table("a|b", "---", ...Array.from({ length: 4000 }, (_, row) => `${side}${row}|${row % 7}`))
    const start = performance.now()
    mergeText(rows("x"), rows("y"), rows("z"))
    expect(performance.now() - start).toBeLessThan(5000)
  })
})

describe("mergeChecklist with tick boxes and tables", () => {
  const item = (text: string): ChecklistItemData => ({ id: "a", text, checked: false, collapsed: false, children: [] })
  const merge = (before: string, local: string, server: string) => mergeChecklist([item(before)], [item(local)], [item(server)]).items[0]!.text

  it("keeps both sides' changes in an entry's text", () => {
    expect(merge("[ ] a [ ] b", "[x] a [ ] b", "[ ] a [x] b")).toBe("[x] a [x] b")
    expect(merge(base, base.replace("|2|", "|3|"), base.replace("|1|", "|4|"))).toBe(base.replace("|2|", "|3|").replace("|1|", "|4|"))
  })

  it("keeps the local text when both sides changed the same", () => {
    expect(merge("[ ] a", "[ ] b", "[ ] c")).toBe("[ ] b")
    expect(merge("plain a", "plain b", "plain c")).toBe("plain b")
  })

  it("keeps the local text when the merged one would be too long", () => {
    const local = `[x] a\n${"b".repeat(1990)}`
    expect(merge("[ ] a\nb", local, "[ ] a and more than ten characters\nb")).toBe(local)
  })
})
