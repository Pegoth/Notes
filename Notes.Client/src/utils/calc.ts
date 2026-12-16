/**
 * The math of `${calc:…}` tags: numbers with a decimal point, the variables of the note's sliders, + - * / ^, parentheses and a few functions.
 * Notes.Droid/Formatting/Calc.cs is a port of this file: both are checked against the calculations in textFormat.cases.json.
 */

/**
 * The values of a note's variables by name, in lower case.
 */
export type CalcVariables = ReadonlyMap<string, number>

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

// #region Parsing
type Token = { kind: "number", value: number } | { kind: "name", name: string } | { kind: "symbol", symbol: string }

const NUMBER = /^(?:\d+(?:\.\d+)?|\.\d+)/
const NAME = /^[A-Z]\w*/i
const SYMBOLS = "+-*/^(),"
// Spaces, tabs and no-break spaces; spelled out, because \s differs between JavaScript and .NET
const SPACES = " \t\u00A0"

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

const FUNCTIONS: Readonly<Record<string, { min: number, max: number, apply: (args: number[]) => number }>> = {
  abs: { min: 1, max: 1, apply: ([x]) => Math.abs(x!) },
  ceil: { min: 1, max: 1, apply: ([x]) => Math.ceil(cleanNumber(x!)) },
  floor: { min: 1, max: 1, apply: ([x]) => Math.floor(cleanNumber(x!)) },
  max: { min: 1, max: Infinity, apply: args => Math.max(...args) },
  min: { min: 1, max: Infinity, apply: args => Math.min(...args) },
  round: { min: 1, max: 2, apply: ([x, digits]) => roundTo(x!, digits === undefined ? 0 : roundDigits(digits)) }
}

/**
 * A recursive descent over: sum = product (("+" | "-") product)*, product = unary (("*" | "/") unary)*, unary = ("+" | "-") unary | power,
 * power = atom ("^" unary)?, atom = number | name | name "(" sum ("," sum)* ")" | "(" sum ")". So -2^2 is -4, and 2^3^2 is 2^9.
 */
class Parser {
  private position = 0
  private depth = 0

  constructor(private readonly tokens: readonly Token[], private readonly variables: CalcVariables) {}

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
 * The expression's value, or undefined when it can't be calculated: a syntax error, an unknown variable or function, a division by zero, or a result that isn't finite or is too large.
 */
export function calculate(expression: string, variables: CalcVariables): number | undefined {
  try {
    const value = new Parser(tokenize(expression), variables).parse()
    return Math.abs(value) < MAX_RESULT ? value + 0 : undefined
  } catch(error) {
    if (error instanceof CalcError) {
      return undefined
    }

    throw error
  }
}
