using System.Diagnostics;
using System.Text.Json;
using Notes.Droid.Formatting;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The Android app's tables (linked from Notes.Droid) against the calculations in cells that the SPA passes too. The tables themselves are among <see cref="TextFormatTests" />' cases.
/// </summary>
public class TableFormatTests
{
    private static readonly JsonElement Tables = LoadTables();

    public static TheoryData<string> CaseNames => new(Tables.EnumerateArray().Select(c => c.GetProperty("name").GetString()!));

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Calculate_MatchesSharedCase(string name)
    {
        var testCase = Tables.EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
        var variables = testCase.TryGetProperty("variables", out var names)
                            ? names.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDouble())
                            : [];

        var table   = TableOf(testCase.GetProperty("input").GetString()!);
        var results = TableFormat.Calculate(table, variables);
        var actual = table.Rows.SelectMany(row => row.Cells)
                          .SelectMany(cell => cell)
                          .Where(run => run.Calc is not null)
                          .Select(run => results[run] is {} value
                                             ? Calc.FormatResult(value, run.Calc!, ".", ",")
                                             : null);

        Assert.Equal(testCase.GetProperty("results").EnumerateArray().Select(result => result.GetString()), actual);
    }

    private static FormatTable TableOf(string text)
        => TextFormat.Parse(text).Single(run => run.Table is not null).Table!;

    private static JsonElement LoadTables()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Droid", "textFormat.cases.json")));
        return document.RootElement.GetProperty("tables").Clone();
    }

    // A shared note's text may be made to be slow
    [Theory]
    [InlineData("[ ]")]
    [InlineData("\\[")]
    [InlineData("|")]
    [InlineData("a|b\n")]
    [InlineData("a|<|<\n")]
    [InlineData("^\n")]
    [InlineData("a|^\n^|<\n")]
    [InlineData("---|")]
    [InlineData("---\n")]
    [InlineData(" ")]
    [InlineData("${table}\n")]
    [InlineData("${table}\na|b\n${/table}\n")]
    [InlineData("${l:https://a.hu}a|b${/l}\n")]
    [InlineData("1|${calc:sum(above)}\n")]
    [InlineData("1")]
    [InlineData("1 ")]
    public void ParseAndCalculate_AreFastWithLongTexts(string part)
    {
        var text  = string.Concat(Enumerable.Repeat(part, 100_000 / part.Length));
        var watch = Stopwatch.StartNew();
        TextFormat.Parse(text);
        foreach (var run in TextFormat.Parse($"${{table}}\n{text}\n${{/table}}"))
            if (run.Table is {} table)
                TableFormat.Calculate(table, new Dictionary<string, double>());

        Assert.InRange(watch.ElapsedMilliseconds, 0, 2000);
    }
}