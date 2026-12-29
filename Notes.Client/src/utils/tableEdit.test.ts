import { describe, expect, it } from "vitest"
import { addTotals, columnCount, deleteColumn, deleteRow, type EditTable, emptyTable, escapeCell, findTableTarget, firstCellStart, insertColumn, insertRow, moveColumn, moveRow, pasteTable, readTableText, renameColumn, setAlign, setCell, tableFromText, toggleHeader, toggleHeaderColumn, toggleLine, unescapeCell, writeTableText } from "@/utils/tableEdit.ts"

const lines = (...rows: string[]) => ["${table}", ...rows, "${/table}"].join("\n")
const read = (text: string) => readTableText(text)!
const cells = (table: EditTable | undefined) => table?.rows.map(row => row.cells)

const shopping = lines("Item  | Qty  | Total", "---   | ---: | ---", "Milk  | 2    | ${calc:[Qty]*[2]}", "Bread | 1    |", "---", "Sum   |      | ${calc:sum(above)}")

describe("cells", () => {
  it.each([
    ["a|b", String.raw`a\|b`],
    ["a", "a"],
    ["${code}a|b${/code}|c", String.raw`${"${code}a|b${/code}"}\|c`],
    ["${l:https://example.com/a|b}x${/l}", "${l:https://example.com/a|b}x${/l}"],
    [String.raw`a\|b`, String.raw`a\\|b`]
  ])("writes %s with its backslashes, and reads it again", (typed, written) => {
    expect(escapeCell(typed)).toBe(written)
    expect(unescapeCell(written)).toBe(typed)
  })

  it("puts a cell on one line, without the spaces around it", () => {
    expect(escapeCell("  a\n\nb ")).toBe("a b")
  })
})

describe("writeTableText", () => {
  it.each([shopping, lines("a|b"), lines("---", "a|b", "c"), "${TABLE: rows }\n| a | b |\n--- | :---:\n| | x |\n  ${/table}"])("keeps a table that didn't change", text => {
    expect(writeTableText(read(text))).toBe(text)
  })

  it("changes only the cell's text", () => {
    expect(writeTableText(setCell(read(shopping), 1, 0, "Oat milk"))).toBe(shopping.replace("Milk", "Oat milk"))
    expect(writeTableText(setCell(read(lines("a | | c")), 0, 1, "b"))).toBe(lines("a | b | c"))
    expect(writeTableText(setCell(read(lines("x", "a||c")), 1, 1, "b"))).toBe(lines("x | |", "a|b|c"))
    expect(writeTableText(setCell(read(lines("a | b |")), 0, 2, "c"))).toBe(lines("a | b | c"))
  })

  it.each<[string, string[][]]>([
    ["empty rows", [["", "", ""], ["", "", ""]]],
    ["one empty cell", [[""], [""]]],
    ["empty cells at both ends", [["a", "b", "c"], ["", "5", ""]]],
    ["hyphens in one cell", [["a", "b"], ["---", ""]]],
    ["a table's tags", [["a"], ["${/table}"], ["${table:rows}"]]],
    ["pipes", [["|", "a|"], ["|a", "||"]]],
    ["code that isn't closed", [["a", "${code}x"], ["b", "${code}y${/code}"]]]
  ])("writes %s so that they are read as the same", (_, rows) => {
    const table = { ...emptyTable(), rows: rows.map(cells => ({ line: false, cells })) }
    const result = read(writeTableText(table))
    expect(result.rows.map(row => Array.from({ length: rows[0]!.length }, (_, column) => (row.cells[column] ?? "").replace(/x\$\{\/code\}$/, "x")))).toEqual(rows)
  })

  it("never makes a line across of a row of hyphens", () => {
    const text = writeTableText({ ...emptyTable(), rows: [["a"], ["---"]].map(cells => ({ line: false, cells })) })
    expect(read(text).rows).toHaveLength(2)
  })

  it("writes and reads random tables", () => {
    let state = 4242
    const random = (below: number) => (state = (state * 48_271) % 2_147_483_647) % below
    const pieces = ["", "a", "|", "\\", "---", ":", " ", "${b}", "${/b}", "[ ]", "${calc:1|2}", "1 000", "${/table}"]
    for (let round = 0; round < 3000; round++) {
      const columns = 1 + random(4)
      const header = random(2) === 0
      const headerColumn = columns > 1 && random(2) === 0
      const rows = Array.from({ length: 1 + random(4) }, (_, row) => ({
        line: row > (header ? 1 : 0) && random(4) === 0,
        cells: Array.from({ length: columns }, () => Array.from({ length: random(4) }, () => pieces[random(pieces.length)]).join("").trim())
      }))
      if (header && rows.length === 1 && rows[0]!.cells.every(cell => /^:?-*:?$/.test(cell))) {
        continue
      }

      const table: EditTable = { ...emptyTable(), header, headerColumn, rows, aligns: random(2) === 0 ? [] : ["right"] }
      const text = writeTableText(table)
      const result = readTableText(text)
      const plain = (table: EditTable | undefined) => table && { header: table.header, headerColumn: table.headerColumn, rows: table.rows.map(row => ({ line: row.line, cells: Array.from({ length: columns }, (_, column) => (row.cells[column] ?? "").replaceAll("\u2010", "-")) })) }
      expect(plain(result), text).toEqual(plain(table))
    }
  })
})

describe("the header column", () => {
  const change = (text: string, ...changes: ((table: EditTable) => EditTable)[]) => writeTableText(changes.reduce((table, change) => change(table), read(text))).split("\n").slice(1, -1)

  it("is turned on and off without changing how the rows are typed", () => {
    const typed = lines("a | b | c", "---", "d|e|f", "| g | h | i |", "j||l")
    expect(change(typed, toggleHeaderColumn)).toEqual(["a || b | c", "---", "d|e|f", "| g | h | i |", "j| |l"])
    expect(change(lines("a || b | c", "--- || ---:", "d || e | f"), toggleHeaderColumn)).toEqual(["a | b | c", "--- || ---:", "d | e | f"])
    expect(change(lines("| a | b |"), toggleHeaderColumn)).toEqual(["| a || b |"])
    expect(change(lines("|b|c"), toggleHeaderColumn)).toEqual(["||b|c"])
    expect(change(lines("a"), toggleHeaderColumn)).toEqual(["a"])
  })

  it("is never made or lost by a cell that is cleared", () => {
    const clear = (row: number, column: number) => (table: EditTable) => setCell(table, row, column, "")
    expect(change(lines("a|b|c", "d|e|f"), clear(0, 1), clear(1, 1))).toEqual(["a| |c", "d||f"])
    expect(change(lines("a||b|c", "d|e|f", "g||h|i"), clear(0, 1), clear(1, 1), clear(2, 1))).toEqual(["a|||c", "d| |f", "g|||i"])
    expect(change(lines("a || b", "c || d"), clear(0, 0), clear(0, 1), clear(1, 0), clear(1, 1))).toEqual(["| || |", " || "])
    expect(cells(read(lines("| || |", " || ")))).toEqual([["", ""], [""]])
  })

  it("stays when rows and columns change, and goes with its column", () => {
    const text = lines("a || b | c", "d | e | f")
    expect(change(text, table => insertRow(table, 0))).toEqual(["| || | |", "a || b | c", "d | e | f"])
    expect(change(text, table => deleteRow(table, 0))).toEqual(["d || e | f"])
    expect(change(text, table => insertColumn(table, 1))).toEqual(["a || | b | c", "d | | e | f"])
    expect(change(text, table => deleteColumn(table, 1))).toEqual(["a || c", "d | f"])
    expect(change(text, table => deleteColumn(table, 0))).toEqual(["b | c", "e | f"])
    expect(change(lines("a || b", "c | d"), table => deleteColumn(table, 1))).toEqual(["a", "c"])
  })

  it("is read from pasted pipes", () => {
    expect(tableFromText("a || b | c\nd | e | f")).toMatchObject({ headerColumn: true, rows: [{ cells: ["a", "b", "c"] }, { cells: ["d", "e", "f"] }] })
  })
})

describe("tableFromText", () => {
  it.each<[string, string, string[][], boolean]>([
    ["tabs", "Item\tQty\nMilk\t2", [["Item", "Qty"], ["Milk", "2"]], true],
    ["quoted cells with tabs, quotes and line breaks", "a\t\"b\n\"\"c\"\"\"\r\nd\te\r\n", [["a", "b \"c\""], ["d", "e"]], false],
    ["semicolons", "Item;Qty\nMilk;2", [["Item", "Qty"], ["Milk", "2"]], true],
    ["a semicolon that isn't in every line", "a; b\nc", [["a; b"], ["c"]], false],
    ["Markdown", "| Item | Qty |\n|------|----:|\n| Milk | a\\|b |", [["Item", "Qty"], ["Milk", "a|b"]], true],
    ["pipes", "a | b\n\nc | d", [["a", "b"], ["c", "d"]], false],
    ["lines", "Milk\nBread\n", [["Milk"], ["Bread"]], false],
    ["a table of a note", "x\n${table:rows}\na|b\n---\nc|d\n${/table}\ny", [["a", "b"], ["c", "d"]], true]
  ])("reads %s", (_, text, rows, header) => {
    const table = tableFromText(text)
    expect(cells(table)).toEqual(rows)
    expect(table!.header).toBe(header)
  })

  it("keeps the sides of a Markdown table's columns", () => {
    expect(tableFromText("a|b\n:-:|--:\n1|2")).toMatchObject({ aligns: ["center", "right"], header: true })
    expect(tableFromText("|a|b|\n|:-----:|-----:|\n|1|2|")!.aligns).toEqual(["center", "right"])
  })

  it("reads nothing from an empty text or from too many columns", () => {
    expect(tableFromText(" \n ")).toBeUndefined()
    expect(tableFromText("a\t".repeat(60))).toBeUndefined()
  })
})

describe("findTableTarget", () => {
  const table = lines("a|b")
  it("finds the table at the caret", () => {
    const text = `x\n${table}\ny`
    for (const caret of [2, 12, 2 + table.length]) {
      expect(findTableTarget(text, caret, caret)).toEqual({ start: 2, end: 2 + table.length, existing: true, text: table })
    }

    expect(findTableTarget(text, 1, 1)).toMatchObject({ existing: false, start: 1, end: 1 })
  })

  it("makes a table of the lines that are selected", () => {
    expect(findTableTarget("x\na;b\nc;d\ny", 3, 8)).toEqual({ start: 2, end: 9, existing: false, text: lines("a | b", "c | d") })
    expect(findTableTarget("a\nb\nc", 0, 2)).toMatchObject({ start: 0, end: 1 })
    expect(cells(read(findTableTarget("x", 1, 1)!.text))).toEqual([["", "", ""], [""], [""]])
  })

  it("finds no place in code", () => {
    expect(findTableTarget("${code}\nx\n${/code}", 9, 9)).toBeUndefined()
  })
})

describe("firstCellStart", () => {
  it("finds the first cell, also of an empty table", () => {
    const text = `x\n${lines("Item | Qty", "---", "Milk | 2")}\n${lines("a|b")}`
    expect(text.slice(firstCellStart(text))).toMatch(/^Item \| Qty\n/)

    // The caret goes between the pipes of an empty table, where the cell can be typed
    const empty = writeTableText(emptyTable())
    const at = firstCellStart(empty)
    expect(cells(read(empty.slice(0, at) + "Item" + empty.slice(at)))?.[0]).toEqual(["Item", "", ""])
  })

  it("is the end of a text without a table", () => {
    expect(firstCellStart("x\ny")).toBe(3)
  })
})

describe("changes", () => {
  const write = (table: EditTable) => writeTableText(table).split("\n").slice(1, -1)
  const small = lines("a|b", "---", "1|2", "3|4", "---", "5|6")

  it("inserts and deletes rows, and keeps the lines across", () => {
    expect(write(insertRow(read(small), 2))).toEqual(["a|b", "---", "1|2", "| |", "3|4", "---", "5|6"])
    expect(write(insertRow(read(small), 3))).toEqual(["a|b", "---", "1|2", "3|4", "| |", "---", "5|6"])
    expect(write(deleteRow(read(small), 3))).toEqual(["a|b", "---", "1|2", "3|4"])
    expect(write(deleteRow(insertRow(read(small), 4), 3))).toEqual(["a|b", "---", "1|2", "3|4", "---", "| |"])
    expect(write(deleteRow(read(small), 0))).toEqual(["1|2", "3|4", "---", "5|6"])
    expect(cells(deleteRow(read(lines("a|b")), 0))).toEqual([["", ""]])
  })

  it("moves rows", () => {
    expect(write(moveRow(read(small), 2, 1))).toEqual(["a|b", "---", "1|2", "5|6", "---", "3|4"])
  })

  it("inserts, deletes and moves columns, with their sides and the calculations that use them by number", () => {
    const table = read(lines("a|b|c", "---|---:|:---:", "1|2|${calc:[1]+[2]+[b]}"))
    expect(write(insertColumn(table, 1))).toEqual(["a | | b | c", "--- | --- | ---: | :---:", "1 | | 2 | ${calc:[1]+[3]+[b]}"])
    expect(write(deleteColumn(table, 0))).toEqual(["b | c", "---: | :---:", "2 | ${calc:[1]+[1]+[b]}"])
    expect(write(moveColumn(table, 0, 1))).toEqual(["b|a|c", "---: | --- | :---:", "2|1|${calc:[2]+[1]+[b]}"])
    expect(columnCount(table)).toBe(3)
  })

  it("makes calculations follow a new header", () => {
    const table = setCell(read(shopping), 0, 1, "Count")
    expect(cells(renameColumn(table, 1, "Qty"))![1]![2]).toBe("${calc:[Count]*[2]}")
    expect(renameColumn(table, 1, "")).toBe(table)
    expect(renameColumn(setCell(table, 0, 0, "qty"), 1, "Qty")).toEqual(setCell(table, 0, 0, "qty"))
  })

  it("sets sides, the header and lines", () => {
    const table = read(lines("a|b", "1|2", "3|4"))
    expect(write(setAlign(table, 1, "center"))).toEqual(["--- | :---:", "a|b", "1|2", "3|4"])
    expect(write(toggleHeader(table))).toEqual(["a|b", "---", "1|2", "3|4"])
    expect(write(toggleLine(table, 1))).toEqual(["---", "a|b", "---", "1|2", "3|4"])
    expect(write(toggleHeader(toggleLine(table, 1)))).toEqual(["a|b", "---", "1|2", "3|4"])
  })

  it("adds totals", () => {
    expect(write(addTotals(read(lines("a|b|c", "---", "x|y|1")), [false, false, true], "Total")).slice(-2)).toEqual(["---", "Total | | ${calc:sum(above)}"])
    expect(write(addTotals(read(lines("a", "---", "1")), [true], "Total")).at(-1)).toBe("${calc:sum(above)}")
  })

  it("pastes into the cells from one on, or in place of an empty table", () => {
    const pasted = tableFromText("x\ty\nz\tw")!
    expect(cells(pasteTable(read(lines("a|b", "1|2")), 1, 1, pasted))).toEqual([["a", "b"], ["1", "x", "y"], ["", "z", "w"]])
    expect(pasteTable({ ...emptyTable(), options: { look: "rows", fit: false, wrap: true, sortable: false } }, 0, 0, pasted)).toMatchObject({ options: { look: "rows", wrap: true }, rows: [{ cells: ["x", "y"] }, { cells: ["z", "w"] }] })
  })
})
