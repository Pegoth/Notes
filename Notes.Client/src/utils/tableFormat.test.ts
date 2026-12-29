import { describe, expect, it } from "vitest"
import { formatResult } from "./calc.ts"
import { calculateTable, orderRows, readNumber, readTableOptions, tableTag } from "./tableFormat.ts"
import cases from "./textFormat.cases.json"
import { parseFormatted } from "./textFormat.ts"

const tableOf = (text: string) => parseFormatted(text).find(run => run.table)!.table!

// The same cases check Notes.Droid's port (Notes.API.Tests/Droid/TableFormatTests.cs)
describe("textFormat.cases.json tables", () => {
  it.each(cases.tables.map(c => [c.name, c] as const))("%s", (_, { input, variables, results }) => {
    const table = tableOf(input)
    const values = calculateTable(table, new Map(Object.entries(variables ?? {})))
    const runs = table.rows.flatMap(row => row.cells.flat()).filter(run => run.calc !== undefined)
    expect(runs.map(run => {
      const value = values.get(run)
      return value === undefined ? null : formatResult(value, run.calc!, { decimal: ".", group: "," })
    })).toEqual(results)
  })
})

describe("calculateTable with 100 000 characters", () => {
  const rows = (row: string) => "${table}\n" + `${row}\n`.repeat(Math.ceil(100_000 / (row.length + 1))) + "${/table}"
  it.each([
    ["totals below each other", "1|${calc:sum(above)}"],
    ["totals of totals", Array.from({ length: 50 }, () => "${calc:sum(left)+sum(above)}").join("|")],
    ["names", Array.from({ length: 50 }, (_, i) => i === 49 ? "1" : `\${calc:[${i + 2}]}`).join("|")],
    ["merged cells", Array.from({ length: 50 }, (_, i) => i === 0 ? "${calc:sum(left)}" : "<").join("|")],
    ["cells merged down", "^|${calc:[1]}|^"],
    ["long numbers", "1".repeat(50_000)],
    ["spaces between digits", "1 ".repeat(50_000)]
  ])("is fast with %s", (_, row) => {
    const table = tableOf(rows(row))
    const start = performance.now()
    calculateTable(table, new Map())
    expect(performance.now() - start).toBeLessThan(1000)
  })
})

describe("orderRows", () => {
  const table = tableOf("${table}\nName|Qty\n---\nb|10 kg\nÁ|x\nc|\na|9\n---\nTotal|${calc:1+1}\nAll|1\n${/table}")
  const results = calculateTable(table, new Map())
  const order = (column: number, down: boolean) => orderRows(table, results, { column, down }, "en").map(({ index, line }) => (line ? "-" : "") + index).join(" ")

  it("keeps the rows as typed, without the header", () => {
    expect(orderRows(table).map(row => row.index)).toEqual([1, 2, 3, 4, 5, 6])
    expect(orderRows(table).map(row => row.line)).toEqual([false, false, false, false, true, false])
  })

  it("sorts between the lines across: numbers, then texts, and empty cells at the end either way", () => {
    expect(order(1, false)).toBe("4 1 2 3 -6 5")
    expect(order(1, true)).toBe("2 1 4 3 -5 6")
    expect(order(0, false)).toBe("4 2 1 3 -6 5")
  })
})

describe("orderRows with merged cells", () => {
  const table = tableOf("${table}\nTeam|Qty|<\n---\nCecil|3|x\n^|9|<\nAnna|7|<\nBela|1|<\n^|2|y\n---\nAll|0\n${/table}")
  const results = calculateTable(table, new Map())
  const order = (column: number, down: boolean) => orderRows(table, results, { column, down }, "en").map(row => (row.joined ? "+" : "") + row.index).join(" ")

  it("keeps the rows together that a cell joins, in the place of the first one", () => {
    expect(order(0, false)).toBe("3 4 +5 1 +2 6")
    expect(order(1, false)).toBe("4 +5 1 +2 3 6")
    expect(order(1, true)).toBe("3 1 +2 4 +5 6")
  })

  it("sorts by the merged cell where a column is covered", () => {
    expect(order(2, false)).toBe("4 +5 3 1 +2 6")
  })
})

describe("readNumber", () => {
  it("reads numbers as people write them", () => {
    expect(["12", "1 250,50 Ft", "$1.5", "-$2", "\u22123 kg", "0"].map(text => readNumber(text))).toEqual([12, 1250.5, 1.5, -2, -3, 0])
    expect(["", "a", "1,2,3", "1.2.3", "1 2", "kg 5"].map(text => readNumber(text))).toEqual(Array.from({ length: 6 }, () => undefined))
  })
})

describe("tableTag", () => {
  it("leaves out the default options and reads back", () => {
    expect(tableTag({ look: "grid", fit: false, wrap: false, sortable: false })).toBe("${table}")
    for (const look of ["grid", "rows", "stripes"] as const) {
      for (const [wrap, sortable] of [[false, false], [false, true], [true, false], [true, true]] as const) {
        for (const fit of [false, true]) {
          const tag = tableTag({ look, fit, wrap, sortable })
          expect(readTableOptions(/:(.*)\}/.exec(tag)?.[1])).toEqual({ look, fit, wrap, sortable })
        }
      }
    }
  })
})
