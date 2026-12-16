using System.Globalization;

namespace Notes.Droid.Formatting;

/// <summary>
///     The math of <c>${calc:…}</c> tags: numbers with a decimal point, the variables of the note's sliders, + - * / ^, parentheses and a few functions.
///     A port of the SPA's <c>Notes.Client/src/utils/calc.ts</c>: both are checked against the calculations in <c>textFormat.cases.json</c> (<c>Notes.API.Tests</c> links this file).
/// </summary>
public static class Calc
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

    private static readonly Dictionary<string, (int Min, int Max, Func<List<double>, double> Apply)> Functions = new(StringComparer.Ordinal)
    {
        ["abs"]   = (1, 1, args => Math.Abs(args[0])),
        ["ceil"]  = (1, 1, args => Math.Ceiling(CleanNumber(args[0]))),
        ["floor"] = (1, 1, args => Math.Floor(CleanNumber(args[0]))),
        ["max"]   = (1, int.MaxValue, args => args.Max()),
        ["min"]   = (1, int.MaxValue, args => args.Min()),
        ["round"] = (1, 2, args => RoundTo(args[0],
                                           args.Count > 1
                                               ? RoundDigits(args[1])
                                               : 0))
    };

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
    ///     The expression's value, or null when it can't be calculated: a syntax error, an unknown variable or function, a division by zero, or a result that isn't finite or is too large.
    /// </summary>
    /// <param name="variables">The values of the note's variables by name, in lower case.</param>
    public static double? Calculate(string expression, IReadOnlyDictionary<string, double> variables)
    {
        try
        {
            var value = new Parser(Tokenize(expression), variables).Parse();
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

    private sealed class CalcException(string message) : Exception(message);

    #region Parsing
    private readonly record struct Token(TokenKind Kind, double Number = 0, string Text = "");

    private enum TokenKind
    {
        Number,
        Name,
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
    /// </summary>
    private sealed class Parser(List<Token> tokens, IReadOnlyDictionary<string, double> variables)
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