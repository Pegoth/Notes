/**
 * The math of `${calc:…}` tags: numbers with a decimal point, the variables of the note's sliders, + - * / ^, parentheses and a few functions.
 * In a table, `[Name]` is a cell of the row and `sum(above)` or `sum(left)` takes the cells above or left of it. A number format may follow after a colon: `${calc:x/3:0.00}`.
 * Notes.Droid/Formatting/Calc.cs is a port of this file: both are checked against the calculations in textFormat.cases.json.
 */

/**
 * The values of a note's variables by name, in lower case.
 */
export type CalcVariables = ReadonlyMap<string, number>

export type CalcRange = "above" | "left"

/**
 * What a calculation in a cell of a table can use of the other cells.
 */
export interface CalcCells {
  // The number in the row's cell of a column, named by its header or its number; undefined when there is none
  cell: (name: string) => number | undefined
  // The numbers above or left of the cell; undefined when one can't be read
  range: (range: CalcRange) => readonly number[] | undefined
}

/**
 * How a language writes numbers.
 */
export interface NumberSeparators {
  decimal: string
  // Between thousands, where a format asks for it
  group: string
}

// A result at least this large is an error: past it the decimals aren't exact any more
const MAX_RESULT = 1e15

// How deep parentheses and function calls may nest; deeper is an error rather than a stack overflow
const MAX_DEPTH = 100

// Twelve significant digits drop the floating-point noise of a result (0.1 + 0.2), so 1.175 rounds to 1.18 like the decimal it stands for
const CLEAN_DIGITS = 12

// round() takes at most this many digits either way
const MAX_ROUND_DIGITS = 10

/**
 * The digits a calc result shows at most after the decimal separator.
 */
export const CALC_DIGITS = 2

class CalcError extends Error {}

/**
 * The value at twelve significant digits, without the floating-point noise of the steps that made it.
 */
export function cleanNumber(value: number): number {
  return Number(value.toPrecision(CLEAN_DIGITS))
}

/**
 * The value rounded to the given number of decimals (negative ones round to tens, hundreds…), halves away from zero.
 */
export function roundTo(value: number, digits: number): number {
  const factor = 10 ** Math.abs(digits)
  const scaled = cleanNumber(digits >= 0 ? cleanNumber(value) * factor : cleanNumber(value) / factor)
  const whole = Math.sign(scaled) * Math.round(Math.abs(scaled))
  // Adding zero turns -0 into 0
  return (digits >= 0 ? whole / factor : whole * factor) + 0
}

/**
 * A number as shown: at most `digits` decimals without trailing zeros, no grouping, the given decimal separator.
 */
export function formatNumber(value: number, decimalSeparator: string, digits = CALC_DIGITS): string {
  const text = roundTo(value, digits).toFixed(digits)
  return (text.includes(".") ? text.replace(/\.?0+$/, "") : text).replace(".", decimalSeparator)
}

// #region Number formats
// The digits before the point, "#" before "0", with commas between them, and those after it, "0" before "#"
const FORMAT = /^(#(?:,?#)*(?:,?0)*|0(?:,?0)*)?(?:\.(?=[0#])(0*)(#*))?$/
// The most digits a format can have before and after the point
const MAX_WHOLE_DIGITS = 15
const MAX_DECIMALS = 10

interface NumberFormat {
  // The digits before the point that are always shown
  whole: number
  grouped: boolean
  // The digits after the point that are always shown, and the most there can be
  least: number
  most: number
}

function readFormat(format: string): NumberFormat | undefined {
  const match = format === "" ? null : FORMAT.exec(format)
  if (!match) {
    return undefined
  }

  const [, whole = "", zeros = "", optional = ""] = match
  const digits = whole.replaceAll(",", "")
  const most = zeros.length + optional.length
  return digits.length > MAX_WHOLE_DIGITS || most > MAX_DECIMALS
    ? undefined
    : { whole: digits.replaceAll("#", "").length, grouped: whole.includes(","), least: zeros.length, most }
}

// The formula and, after the first colon outside brackets, the format
function splitFormat(calc: string): { formula: string, format?: string } {
  let inBrackets = false
  for (let position = 0; position < calc.length; position++) {
    const char = calc[position]
    if (char === "[" || char === "]") {
      inBrackets = char === "["
    } else if (char === ":" && !inBrackets) {
      return { formula: calc.slice(0, position), format: trimSpaces(calc.slice(position + 1)) }
    }
  }

  return { formula: calc }
}

/**
 * A calculation's result as shown: in the calculation's own format, or with at most two decimals and no trailing zeros.
 * @param value What `calculate` gave for it.
 */
export function formatResult(value: number, calc: string, separators: NumberSeparators): string {
  const { format } = splitFormat(calc)
  const parts = format === undefined ? undefined : readFormat(format)
  if (!parts) {
    return formatNumber(value, separators.decimal)
  }

  const rounded = roundTo(value, parts.most)
  const [digits, decimals = ""] = Math.abs(rounded).toFixed(parts.most).split(".") as [string, string?]
  let whole = (digits === "0" ? "" : digits).padStart(parts.whole, "0")
  if (parts.grouped) {
    whole = whole.replaceAll(/\B(?=(?:\d{3})+$)/g, () => separators.group)
  }

  let end = decimals.length
  while (end > parts.least && decimals[end - 1] === "0") {
    end--
  }

  return (rounded < 0 ? "-" : "") + whole + (end > 0 ? separators.decimal + decimals.slice(0, end) : "")
}
// #endregion

// #region Parsing
type Token = { kind: "number", value: number } | { kind: "name" | "cell", name: string } | { kind: "symbol", symbol: string }

const NUMBER = /^(?:\d+(?:\.\d+)?|\.\d+)/
const NAME = /^[A-Z]\w*/i
const SYMBOLS = "+-*/^(),"
// Spaces, tabs and no-break spaces; spelled out, because \s differs between JavaScript and .NET
const SPACES = " \t\u00A0"

/**
 * The text without the spaces, tabs and no-break spaces around it. A loop, because a regex that looks for them at the end takes a step for every pair of spaces in a long row of them.
 */
export function trimSpaces(text: string): string {
  let start = 0
  let end = text.length
  while (start < end && SPACES.includes(text[start]!)) {
    start++
  }

  while (end > start && SPACES.includes(text[end - 1]!)) {
    end--
  }

  return text.slice(start, end)
}

function tokenize(expression: string): Token[] {
  const tokens: Token[] = []
  for (let position = 0; position < expression.length;) {
    const rest = expression.slice(position)
    const char = rest[0]!
    if (SPACES.includes(char)) {
      position++
      continue
    }

    const number = NUMBER.exec(rest)
    if (number) {
      tokens.push({ kind: "number", value: Number(number[0]) })
      position += number[0].length
      continue
    }

    const name = NAME.exec(rest)
    if (name) {
      tokens.push({ kind: "name", name: name[0].toLowerCase() })
      position += name[0].length
      continue
    }

    if (char === "[") {
      const end = expression.indexOf("]", position)
      if (end === -1) {
        throw new CalcError("Expected ']'.")
      }

      tokens.push({ kind: "cell", name: trimSpaces(expression.slice(position + 1, end)) })
      position = end + 1
      continue
    }

    if (!SYMBOLS.includes(char)) {
      throw new CalcError(`Unexpected '${char}'.`)
    }

    tokens.push({ kind: "symbol", symbol: char })
    position++
  }

  return tokens
}

function checked(value: number): number {
  if (!Number.isFinite(value)) {
    throw new CalcError("Not a finite number.")
  }

  return value
}

function roundDigits(value: number): number {
  const digits = cleanNumber(value)
  if (!Number.isInteger(digits) || Math.abs(digits) > MAX_ROUND_DIGITS) {
    throw new CalcError("Invalid digits.")
  }

  return digits
}

interface CalcFunction {
  min: number
  max: number
  apply: (args: readonly number[]) => number
  // It takes a table's cells too, and these many at least
  leastCells?: number
}

const sum = (args: readonly number[]) => args.reduce((total, value) => total + value, 0)

// Loops, not Math.max(...args): a call takes only so many arguments
const FUNCTIONS: Readonly<Record<string, CalcFunction>> = {
  abs: { min: 1, max: 1, apply: ([x]) => Math.abs(x!) },
  avg: { min: 1, max: Infinity, apply: args => sum(args) / args.length, leastCells: 1 },
  ceil: { min: 1, max: 1, apply: ([x]) => Math.ceil(cleanNumber(x!)) },
  count: { min: 1, max: Infinity, apply: args => args.length, leastCells: 0 },
  floor: { min: 1, max: 1, apply: ([x]) => Math.floor(cleanNumber(x!)) },
  max: { min: 1, max: Infinity, apply: args => args.reduce((most, value) => Math.max(most, value), -Infinity), leastCells: 1 },
  min: { min: 1, max: Infinity, apply: args => args.reduce((least, value) => Math.min(least, value), Infinity), leastCells: 1 },
  round: { min: 1, max: 2, apply: ([x, digits]) => roundTo(x!, digits === undefined ? 0 : roundDigits(digits)) },
  sum: { min: 1, max: Infinity, apply: sum, leastCells: 0 }
}

/**
 * A recursive descent over: sum = product (("+" | "-") product)*, product = unary (("*" | "/") unary)*, unary = ("+" | "-") unary | power,
 * power = atom ("^" unary)?, atom = number | name | name "(" sum ("," sum)* ")" | "(" sum ")". So -2^2 is -4, and 2^3^2 is 2^9.
 * In a table an atom can also be [Name], or name "(" ("above" | "left") ")".
 */
class Parser {
  private position = 0
  private depth = 0

  constructor(private readonly tokens: readonly Token[], private readonly variables: CalcVariables, private readonly cells?: CalcCells) {}

  parse(): number {
    const value = this.sum()
    if (this.position < this.tokens.length) {
      throw new CalcError("Unexpected token.")
    }

    return value
  }

  private peek(symbol: string): boolean {
    const token = this.tokens[this.position]
    return token?.kind === "symbol" && token.symbol === symbol
  }

  private take(symbol: string): boolean {
    if (this.peek(symbol)) {
      this.position++
      return true
    }

    return false
  }

  private expect(symbol: string) {
    if (!this.take(symbol)) {
      throw new CalcError(`Expected '${symbol}'.`)
    }
  }

  private sum(): number {
    let value = this.product()
    for (;;) {
      if (this.take("+")) {
        value = checked(value + this.product())
      } else if (this.take("-")) {
        value = checked(value - this.product())
      } else {
        return value
      }
    }
  }

  private product(): number {
    let value = this.unary()
    for (;;) {
      if (this.take("*")) {
        value = checked(value * this.unary())
      } else if (this.take("/")) {
        const divisor = this.unary()
        if (divisor === 0) {
          throw new CalcError("Division by zero.")
        }

        value = checked(value / divisor)
      } else {
        return value
      }
    }
  }

  private unary(): number {
    if (this.take("-")) {
      return this.nested(() => -this.unary())
    }

    if (this.take("+")) {
      return this.nested(() => this.unary())
    }

    return this.power()
  }

  private power(): number {
    const base = this.atom()
    return this.take("^") ? checked(base ** this.nested(() => this.unary())) : base
  }

  private atom(): number {
    const token = this.tokens[this.position++]
    if (token?.kind === "number") {
      return token.value
    }

    if (token?.kind === "symbol" && token.symbol === "(") {
      const value = this.nested(() => this.sum())
      this.expect(")")
      return value
    }

    if (token?.kind === "cell") {
      const value = this.cells?.cell(token.name)
      if (value === undefined) {
        throw new CalcError(`No number in '${token.name}'.`)
      }

      return value
    }

    if (token?.kind !== "name") {
      throw new CalcError("Expected a number, a name or '('.")
    }

    if (!this.take("(")) {
      const value = this.variables.get(token.name)
      if (value === undefined) {
        throw new CalcError(`Unknown variable '${token.name}'.`)
      }

      return value
    }

    const func = Object.hasOwn(FUNCTIONS, token.name) ? FUNCTIONS[token.name] : undefined
    if (!func) {
      throw new CalcError(`Unknown function '${token.name}'.`)
    }

    const cells = func.leastCells === undefined ? undefined : this.range()
    if (cells) {
      if (cells.length < func.leastCells!) {
        throw new CalcError("No cells to calculate with.")
      }

      return checked(func.apply(cells))
    }

    const args = this.nested(() => {
      const values = [this.sum()]
      while (this.take(",")) {
        values.push(this.sum())
      }

      return values
    })

    this.expect(")")
    if (args.length < func.min || args.length > func.max) {
      throw new CalcError(`Wrong number of arguments for '${token.name}'.`)
    }

    return checked(func.apply(args))
  }

  // The cells that "above)" or "left)" stand for: always a call's only argument, so a call takes each cell once
  private range(): readonly number[] | undefined {
    const token = this.tokens[this.position]
    const next = this.tokens[this.position + 1]
    if (!this.cells || token?.kind !== "name" || (token.name !== "above" && token.name !== "left") || next?.kind !== "symbol" || next.symbol !== ")") {
      return undefined
    }

    const cells = this.cells.range(token.name)
    if (!cells) {
      throw new CalcError("A cell isn't a number.")
    }

    this.position += 2
    return cells
  }

  private nested<T>(parse: () => T): T {
    if (++this.depth > MAX_DEPTH) {
      throw new CalcError("Nested too deep.")
    }

    try {
      return parse()
    } finally {
      this.depth--
    }
  }
}
// #endregion

/**
 * The value of a `${calc:…}` tag's expression, which may end with a number format, or undefined when it can't be calculated: a syntax error, an unknown variable or function,
 * a division by zero, a result that isn't finite or is too large, or a format that isn't one.
 * @param cells The table around the calculation.
 */
export function calculate(expression: string, variables: CalcVariables, cells?: CalcCells): number | undefined {
  const { formula, format } = splitFormat(expression)
  if (format !== undefined && !readFormat(format)) {
    return undefined
  }

  try {
    const value = new Parser(tokenize(formula), variables, cells).parse()
    return Math.abs(value) < MAX_RESULT ? value + 0 : undefined
  } catch(error) {
    if (error instanceof CalcError) {
      return undefined
    }

    throw error
  }
}
