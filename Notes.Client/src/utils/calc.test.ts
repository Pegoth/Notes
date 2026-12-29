import { describe, expect, it } from "vitest"
import { calculate, formatNumber, formatResult, roundTo } from "./calc.ts"
import cases from "./textFormat.cases.json"

// The same cases check Notes.Droid's port (Notes.API.Tests/Droid/CalcTests.cs)
describe("textFormat.cases.json calculations", () => {
  it.each(cases.calculations.map(c => [c.expression, c] as const))("%s", (_, { expression, variables, result }) => {
    const value = calculate(expression, new Map(Object.entries(variables ?? {})))
    expect(value === undefined ? null : formatResult(value, expression, { decimal: ".", group: "," })).toBe(result)
  })
})

describe("calculate", () => {
  it("takes parentheses up to 100 deep", () => {
    expect(calculate(`${"(".repeat(100)}1${")".repeat(100)}`, new Map())).toBe(1)
    expect(calculate(`${"(".repeat(101)}1${")".repeat(101)}`, new Map())).toBeUndefined()
    expect(calculate(`${"-".repeat(101)}1`, new Map())).toBeUndefined()
  })
})

describe("formatResult", () => {
  it("uses the given separators, and at most two decimals without a format", () => {
    const separators = { decimal: ",", group: "\u00A0" }
    expect(formatResult(1_234_567.891, "x:#,##0.0", separators)).toBe("1\u00A0234\u00A0567,9")
    expect(formatResult(1_234_567.891, "x", separators)).toBe("1234567,89")
  })

  it("doesn't take a colon in a column's name for a format", () => {
    expect(formatResult(1.5, "[a:0]", { decimal: ".", group: "," })).toBe("1.5")
    expect(calculate("[a:0]*2:0.0", new Map(), { cell: name => name === "a:0" ? 3 : undefined, range: () => [] })).toBe(6)
  })
})

describe("formatNumber", () => {
  it("uses the given decimal separator", () => {
    expect(formatNumber(4.7, ",")).toBe("4,7")
    expect(formatNumber(-1234.5, ",")).toBe("-1234,5")
    expect(formatNumber(200, ",")).toBe("200")
  })

  it("shows the given number of decimals at most", () => {
    expect(formatNumber(0.125, ".", 3)).toBe("0.125")
    expect(formatNumber(0.125, ".", 0)).toBe("0")
    expect(formatNumber(2.5, ".", 0)).toBe("3")
  })
})

describe("roundTo", () => {
  it("rounds halves away from zero", () => {
    expect(roundTo(1.175, 2)).toBe(1.18)
    expect(roundTo(-1.175, 2)).toBe(-1.18)
    expect(roundTo(-0.4, 0)).toBe(0)
    expect(Object.is(roundTo(-0.4, 0), 0)).toBe(true)
  })
})
