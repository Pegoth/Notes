using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Notes.Droid.Formatting;

public enum CalcRange
{
    Above,
    Left
}

/// <summary>
///     What a calculation in a cell of a table can use of the other cells.
/// </summary>
public interface ICalcCells
{
    /// <summary>
    ///     The number in the row's cell of a column, named by its header or its number; null when there is none.
    /// </summary>
    double? Cell(string name);

    /// <summary>
    ///     The numbers above or left of the cell; null when one can't be read.
    /// </summary>
    List<double>? Range(CalcRange range);
}

/// <summary>
///     The math of <c>${calc:…}</c> tags: numbers with a decimal point, the variables of the note's sliders, + - * / ^, parentheses and a few functions.
///     In a table, <c>[Name]</c> is a cell of the row and <c>sum(above)</c> or <c>sum(left)</c> takes the cells above or left of it. A number format may follow after a colon:
///     <c>${calc:x/3:0.00}</c>.
///     A port of the SPA's <c>Notes.Client/src/utils/calc.ts</c>: both are checked against the calculations in <c>textFormat.cases.json</c> (<c>Notes.API.Tests</c> links this file).
/// </summary>
public static partial class Calc
{
    /// <summary>
    ///     The digits a result shows at most after the decimal separator.
    /// </summary>
    public const int Digits = 2;

    // A result at least this large is an error: past it the decimals aren't exact any more
    private const double MaxResult = 1e15;

    // How deep parentheses and function calls may nest; deeper is an error rather than a stack overflow
    private const int MaxDepth = 100;

    // round() takes at most this many digits either way
    private const int MaxRoundDigits = 10;

    // The most digits a format can have before and after the point
    private const int MaxWholeDigits = 15;
    private const int MaxDecimals    = 10;

    // LeastCells: the function takes a table's cells too, and these many at least
    private static readonly Dictionary<string, (int Min, int Max, Func<List<double>, double> Apply, int? LeastCells)> Functions = new(StringComparer.Ordinal)
    {
        ["abs"]   = (1, 1, args => Math.Abs(args[0]), null),
        ["avg"]   = (1, int.MaxValue, args => args.Sum() / args.Count, 1),
        ["ceil"]  = (1, 1, args => Math.Ceiling(CleanNumber(args[0])), null),
        ["count"] = (1, int.MaxValue, args => args.Count, 0),
        ["floor"] = (1, 1, args => Math.Floor(CleanNumber(args[0])), null),
        ["max"]   = (1, int.MaxValue, args => args.Max(), 1),
        ["min"]   = (1, int.MaxValue, args => args.Min(), 1),
        ["round"] = (1, 2, args => RoundTo(args[0],
                                           args.Count > 1
                                               ? RoundDigits(args[1])
                                               : 0), null),
        ["sum"] = (1, int.MaxValue, args => args.Sum(), 0)
    };

    /// <summary>
    ///     The text without the spaces, tabs and no-break spaces around it; spelled out, because trimming differs between JavaScript and .NET.
    /// </summary>
    public static string TrimSpaces(string text)
        => text.Trim(' ', '\t', '\u00A0');

    /// <summary>
    ///     The value at twelve significant digits, without the floating-point noise of the steps that made it (0.1 + 0.2), so 1.175 rounds to 1.18 like the decimal it stands for.
    /// </summary>
    public static double CleanNumber(double value)
        => double.Parse(value.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>
    ///     The value rounded to the given number of decimals (negative ones round to tens, hundreds…), halves away from zero.
    /// </summary>
    public static double RoundTo(double value, int digits)
    {
        var factor = Math.Pow(10, Math.Abs(digits));
        var scaled = CleanNumber(digits >= 0
                                     ? CleanNumber(value) * factor
                                     : CleanNumber(value) / factor);

        var whole = Math.Sign(scaled) * Math.Round(Math.Abs(scaled), MidpointRounding.AwayFromZero);

        // Adding zero turns -0 into 0
        return (digits >= 0
                    ? whole / factor
                    : whole * factor)
             + 0.0;
    }

    /// <summary>
    ///     A number as shown: at most <paramref name="digits" /> decimals without trailing zeros, no grouping, the given decimal separator.
    /// </summary>
    public static string FormatNumber(double value, string decimalSeparator, int digits = Digits)
    {
        var text = RoundTo(value, digits).ToString("F" + digits, CultureInfo.InvariantCulture);
        if (text.Contains('.'))
            text = text.TrimEnd('0').TrimEnd('.');

        return text.Replace(".", decimalSeparator, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A calculation's result as shown: in the calculation's own format, or with at most two decimals and no trailing zeros.
    /// </summary>
    /// <param name="value">What <see cref="Calculate" /> gave for it.</param>
    /// <param name="groupSeparator">Between thousands, where the format asks for it.</param>
    public static string FormatResult(double value, string calc, string decimalSeparator, string groupSeparator)
    {
        if (SplitFormat(calc).Format is not {} format || ReadFormat(format) is not var (leastWhole, grouped, least, most))
            return FormatNumber(value, decimalSeparator);

        var rounded  = RoundTo(value, most);
        var parts    = Math.Abs(rounded).ToString("F" + most, CultureInfo.InvariantCulture).Split('.');
        var decimals = parts.Length > 1
                           ? parts[1]
                           : "";

        var whole = (parts[0] == "0"
                         ? ""
                         : parts[0]).PadLeft(leastWhole, '0');

        var result = new StringBuilder(rounded < 0
                                           ? "-"
                                           : "");

        for (var index = 0; index < whole.Length; index++)
        {
            if (grouped && index > 0 && (whole.Length - index) % 3 == 0)
                result.Append(groupSeparator);

            result.Append(whole[index]);
        }

        var end = decimals.Length;
        while (end > least && decimals[end - 1] == '0')
            end--;

        if (end > 0)
            result.Append(decimalSeparator).Append(decimals, 0, end);

        return result.ToString();
    }

    /// <summary>
    ///     The value of a <c>${calc:…}</c> tag's expression, which may end with a number format, or null when it can't be calculated: a syntax error, an unknown variable or function,
    ///     a division by zero, a result that isn't finite or is too large, or a format that isn't one.
    /// </summary>
    /// <param name="variables">The values of the note's variables by name, in lower case.</param>
    /// <param name="cells">The table around the calculation.</param>
    public static double? Calculate(string expression, IReadOnlyDictionary<string, double> variables, ICalcCells? cells = null)
    {
        var (formula, format) = SplitFormat(expression);
        if (format is not null && ReadFormat(format) is null)
            return null;

        try
        {
            var value = new Parser(Tokenize(formula), variables, cells).Parse();
            return Math.Abs(value) < MaxResult
                       ? value + 0.0
                       : null;
        }
        catch (CalcException)
        {
            return null;
        }
    }

    private static double Checked(double value)
        => double.IsFinite(value)
               ? value
               : throw new CalcException("Not a finite number.");

    private static int RoundDigits(double value)
    {
        var digits = CleanNumber(value);
        return double.IsInteger(digits) && Math.Abs(digits) <= MaxRoundDigits
                   ? (int) digits
                   : throw new CalcException("Invalid digits.");
    }

    // The digits before the point that are always shown, whether there are separators between thousands, and the least and the most digits after the point
    private static (int Whole, bool Grouped, int Least, int Most)? ReadFormat(string format)
    {
        var match = FormatPattern().Match(format);
        if (format.Length == 0 || !match.Success)
            return null;

        var digits = match.Groups[1].Value.Replace(",", "", StringComparison.Ordinal);
        var least  = match.Groups[2].Length;
        var most   = least + match.Groups[3].Length;
        return digits.Length > MaxWholeDigits || most > MaxDecimals
                   ? null
                   : (digits.Count(c => c == '0'), match.Groups[1].Value.Contains(','), least, most);
    }

    // The formula and, after the first colon outside brackets, the format
    private static (string Formula, string? Format) SplitFormat(string calc)
    {
        var inBrackets = false;
        for (var position = 0; position < calc.Length; position++)
            switch (calc[position])
            {
                case '[':
                    inBrackets = true;
                    break;
                case ']':
                    inBrackets = false;
                    break;
                case ':' when !inBrackets:
                    return (calc[..position], TrimSpaces(calc[(position + 1)..]));
            }

        return (calc, null);
    }

    // The digits before the point, "#" before "0", with commas between them, and those after it, "0" before "#"
    [GeneratedRegex(@"^(#(?:,?#)*(?:,?0)*|0(?:,?0)*)?(?:\.(?=[0#])(0*)(#*))?\z")]
    private static partial Regex FormatPattern();

    private sealed class CalcException(string message) : Exception(message);

    #region Parsing
    private readonly record struct Token(TokenKind Kind, double Number = 0, string Text = "");

    private enum TokenKind
    {
        Number,
        Name,
        Cell,
        Symbol
    }

    // Spaces, tabs and no-break spaces; spelled out, because \s differs between JavaScript and .NET
    private static bool IsSpace(char c)
        => c is ' ' or '\t' or '\u00A0';

    private static bool IsDigit(char c)
        => c is >= '0' and <= '9';

    private static bool IsLetter(char c)
        => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    private static List<Token> Tokenize(string expression)
    {
        var tokens = new List<Token>();
        for (var position = 0; position < expression.Length;)
        {
            var c = expression[position];
            if (IsSpace(c))
            {
                position++;
                continue;
            }

            // Digits with a decimal part, or only a decimal part
            if (IsDigit(c) || c == '.' && position + 1 < expression.Length && IsDigit(expression[position + 1]))
            {
                var start = position;
                while (position < expression.Length && IsDigit(expression[position]))
                    position++;

                if (position + 1 < expression.Length && expression[position] == '.' && IsDigit(expression[position + 1]))
                {
                    position++;
                    while (position < expression.Length && IsDigit(expression[position]))
                        position++;
                }

                tokens.Add(new(TokenKind.Number, double.Parse(expression[start..position], CultureInfo.InvariantCulture)));
                continue;
            }

            if (IsLetter(c))
            {
                var start = position;
                while (position < expression.Length && (IsLetter(expression[position]) || IsDigit(expression[position]) || expression[position] == '_'))
                    position++;

                tokens.Add(new(TokenKind.Name, Text: expression[start..position].ToLowerInvariant()));
                continue;
            }

            if (c == '[')
            {
                var end = expression.IndexOf(']', position);
                if (end == -1)
                    throw new CalcException("Expected ']'.");

                tokens.Add(new(TokenKind.Cell, Text: TrimSpaces(expression[(position + 1)..end])));
                position = end + 1;
                continue;
            }

            if (!"+-*/^(),".Contains(c))
                throw new CalcException($"Unexpected '{c}'.");

            tokens.Add(new(TokenKind.Symbol, Text: c.ToString()));
            position++;
        }

        return tokens;
    }

    /// <summary>
    ///     A recursive descent over: sum = product (("+" | "-") product)*, product = unary (("*" | "/") unary)*, unary = ("+" | "-") unary | power,
    ///     power = atom ("^" unary)?, atom = number | name | name "(" sum ("," sum)* ")" | "(" sum ")". So -2^2 is -4, and 2^3^2 is 2^9.
    ///     In a table an atom can also be [Name], or name "(" ("above" | "left") ")".
    /// </summary>
    private sealed class Parser(List<Token> tokens, IReadOnlyDictionary<string, double> variables, ICalcCells? cells)
    {
        private int depth;
        private int position;

        public double Parse()
        {
            var value = Sum();
            return position < tokens.Count
                       ? throw new CalcException("Unexpected token.")
                       : value;
        }

        private bool Take(string symbol)
        {
            if (position >= tokens.Count || tokens[position] is not { Kind: TokenKind.Symbol } token || token.Text != symbol)
                return false;

            position++;
            return true;
        }

        private void Expect(string symbol)
        {
            if (!Take(symbol))
                throw new CalcException($"Expected '{symbol}'.");
        }

        private double Sum()
        {
            var value = Product();
            while (true)
                if (Take("+"))
                    value = Checked(value + Product());
                else if (Take("-"))
                    value = Checked(value - Product());
                else
                    return value;
        }

        private double Product()
        {
            var value = Unary();
            while (true)
                if (Take("*"))
                    value = Checked(value * Unary());
                else if (Take("/"))
                {
                    var divisor = Unary();
                    if (divisor == 0)
                        throw new CalcException("Division by zero.");

                    value = Checked(value / divisor);
                }
                else
                    return value;
        }

        private double Unary()
        {
            if (Take("-"))
                return Nested(() => -Unary());

            return Take("+")
                       ? Nested(Unary)
                       : Power();
        }

        private double Power()
        {
            var value = Atom();
            return Take("^")
                       ? Checked(Math.Pow(value, Nested(Unary)))
                       : value;
        }

        private double Atom()
        {
            if (position >= tokens.Count)
                throw new CalcException("Expected a number, a name or '('.");

            var token = tokens[position++];
            switch (token.Kind)
            {
                case TokenKind.Number:
                    return token.Number;
                case TokenKind.Symbol when token.Text == "(":
                {
                    var value = Nested(Sum);
                    Expect(")");
                    return value;
                }
                case TokenKind.Cell:
                    return cells?.Cell(token.Text) ?? throw new CalcException($"No number in '{token.Text}'.");
                case TokenKind.Name:
                    break;
                default:
                    throw new CalcException("Expected a number, a name or '('.");
            }

            if (!Take("("))
                return variables.TryGetValue(token.Text, out var variable)
                           ? variable
                           : throw new CalcException($"Unknown variable '{token.Text}'.");

            if (!Functions.TryGetValue(token.Text, out var function))
                throw new CalcException($"Unknown function '{token.Text}'.");

            if (function.LeastCells is {} leastCells && TakeRange() is {} numbers)
                return numbers.Count < leastCells
                           ? throw new CalcException("No cells to calculate with.")
                           : Checked(function.Apply(numbers));

            var args = Nested(() =>
            {
                var values = new List<double> { Sum() };
                while (Take(","))
                    values.Add(Sum());

                return values;
            });

            Expect(")");
            if (args.Count < function.Min || args.Count > function.Max)
                throw new CalcException($"Wrong number of arguments for '{token.Text}'.");

            return Checked(function.Apply(args));
        }

        // The cells that "above)" or "left)" stand for: always a call's only argument, so a call takes each cell once
        private List<double>? TakeRange()
        {
            if (cells is null || position + 1 >= tokens.Count || tokens[position] is not { Kind: TokenKind.Name, Text: "above" or "left" } token || tokens[position + 1] is not { Kind: TokenKind.Symbol, Text: ")" })
                return null;

            var numbers = cells.Range(token.Text == "above"
                                          ? CalcRange.Above
                                          : CalcRange.Left)
                       ?? throw new CalcException("A cell isn't a number.");

            position += 2;
            return numbers;
        }

        private T Nested<T>(Func<T> parse)
        {
            if (++depth > MaxDepth)
                throw new CalcException("Nested too deep.");

            try
            {
                return parse();
            }
            finally
            {
                depth--;
            }
        }
    }
    #endregion
}