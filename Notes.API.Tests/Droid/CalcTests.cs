using System.Text.Json;
using Notes.Droid.Formatting;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The Android app's calculator (linked from Notes.Droid) against the calculations the SPA's calculator passes too.
/// </summary>
public class CalcTests
{
    private static readonly JsonElement Calculations = LoadCalculations();

    public static TheoryData<int> CalculationIndexes => new(Enumerable.Range(0, Calculations.GetArrayLength()));

    [Theory]
    [MemberData(nameof(CalculationIndexes))]
    public void Calculate_MatchesSharedCase(int index)
    {
        var testCase = Calculations[index];
        var variables = testCase.TryGetProperty("variables", out var names)
                            ? names.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble())
                            : [];

        var expected = testCase.GetProperty("result").GetString();
        var actual = Calc.Calculate(testCase.GetProperty("expression").GetString()!, variables) is {} value
                         ? Calc.FormatResult(value, testCase.GetProperty("expression").GetString()!, ".", ",")
                         : null;

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(4.7, ",", 2, "4,7")]
    [InlineData(-1234.5, ",", 2, "-1234,5")]
    [InlineData(200, ",", 2, "200")]
    [InlineData(0.125, ".", 3, "0.125")]
    [InlineData(0.125, ".", 0, "0")]
    [InlineData(2.5, ".", 0, "3")]
    public void FormatNumber_UsesTheSeparatorAndDigits(double value, string separator, int digits, string expected)
        => Assert.Equal(expected, Calc.FormatNumber(value, separator, digits));

    [Theory]
    [InlineData("x:#,##0.0", "1_234_567,9")]
    [InlineData("x", "1234567,89")]
    public void FormatResult_UsesTheSeparators(string calc, string expected)
        => Assert.Equal(expected, Calc.FormatResult(1234567.891, calc, ",", "_"));

    private static JsonElement LoadCalculations()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Droid", "textFormat.cases.json")));
        return document.RootElement.GetProperty("calculations").Clone();
    }

    [Fact]
    public void Calculate_TakesParenthesesUpTo100Deep()
    {
        Assert.Equal(1, Calc.Calculate($"{new string('(', 100)}1{new string(')', 100)}", new Dictionary<string, double>()));
        Assert.Null(Calc.Calculate($"{new string('(', 101)}1{new string(')', 101)}", new Dictionary<string, double>()));
        Assert.Null(Calc.Calculate($"{new string('-', 101)}1", new Dictionary<string, double>()));
    }

    [Fact]
    public void RoundTo_RoundsHalvesAwayFromZero()
    {
        Assert.Equal(1.18, Calc.RoundTo(1.175, 2));
        Assert.Equal(-1.18, Calc.RoundTo(-1.175, 2));
        Assert.False(double.IsNegative(Calc.RoundTo(-0.4, 0)));
    }
}