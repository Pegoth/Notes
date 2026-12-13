using System.Globalization;
using System.Text.Json;
using Notes.Droid.Formatting;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The Android app's text format parser (linked from Notes.Droid, which a net11.0 project can't reference) against the cases the SPA's parser passes too.
/// </summary>
public class TextFormatTests
{
    private static readonly JsonElement Cases = LoadCases();

    public static TheoryData<string> CaseNames => new(Cases.GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("name").GetString()!));

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Parse_MatchesSharedCase(string name)
    {
        var testCase = Cases.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
        var expected = testCase.GetProperty("runs").EnumerateArray().Select(Describe).ToList();
        var actual   = TextFormat.Parse(testCase.GetProperty("input").GetString()!).Select(Describe).ToList();

        Assert.Equal(expected, actual);
    }

    private static JsonElement LoadCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Droid", "textFormat.cases.json")));
        return document.RootElement.Clone();
    }

    // A run as text, with only the set properties; the two overloads must describe equal runs the same way
    private static string Describe(JsonElement run)
        => JsonSerializer.Serialize(new SortedDictionary<string, object?>(run.EnumerateObject()
                                                                             .ToDictionary(p => p.Name,
                                                                                           object? (p) => p.Value.ValueKind == JsonValueKind.Array
                                                                                                              ? JsonSerializer.Serialize(p.Value.EnumerateArray().Select(e => e.GetString()))
                                                                                                              : p.Value.ToString())));

    private static string Describe(FormatRun run)
    {
        var properties = new SortedDictionary<string, object?> { ["text"] = run.Text };
        if (run.Separator)
            properties["separator"] = "True";

        if (run.Bold)
            properties["bold"] = "True";

        if (run.Italic)
            properties["italic"] = "True";

        if (run.Underline)
            properties["underline"] = "True";

        if (run.Color is {} color)
            properties["color"] = color;

        if (run.Size is {} size)
            properties["size"] = size.ToString(CultureInfo.InvariantCulture);

        if (run.Scripts.Count > 0)
            properties["scripts"] = JsonSerializer.Serialize(run.Scripts.Select(script => script == FormatScript.Power
                                                                                              ? "power"
                                                                                              : "subscript"));

        if (run.Code != FormatCode.None)
            properties["code"] = run.Code == FormatCode.Inline
                                     ? "inline"
                                     : "block";

        return JsonSerializer.Serialize(properties);
    }

    [Theory]
    [InlineData("---", true)]
    [InlineData("----------", true)]
    [InlineData("--", false)]
    [InlineData(" ---", false)]
    [InlineData("--- ", false)]
    [InlineData("---\n", false)]
    [InlineData("${b}---${/b}", false)]
    [InlineData("", false)]
    public void IsSeparator_TakesOnlyHyphens(string line, bool expected)
        => Assert.Equal(expected, TextFormat.IsSeparator(line));

    [Fact]
    public void Colors_And_Sizes_MatchTheSpa()
    {
        var colors = Cases.GetProperty("colors")
                          .EnumerateObject()
                          .ToDictionary(p => p.Name, p => (p.Value.GetProperty("light").GetString()!, p.Value.GetProperty("dark").GetString()!));

        Assert.Equal(colors, TextFormat.Colors);
        Assert.Equal(Cases.GetProperty("sizes").EnumerateArray().Select(s => s.GetSingle()), TextFormat.Sizes);
    }

    [Fact]
    public void SplitLines_CutsRunsAtLineBreaks()
    {
        var lines = TextFormat.SplitLines(TextFormat.Parse("a${b}b\n\nc${/b}d\n"));

        Assert.Equal(["a|b", "", "c|d", ""], lines.Select(line => string.Join("|", line.Select(run => run.Text))));
        Assert.True(lines[2][0].Bold);
        Assert.False(lines[2][1].Bold);
    }

    [Fact]
    public void SplitLines_KeepsSeparatorsOnLinesOfTheirOwn()
    {
        var lines = TextFormat.SplitLines(TextFormat.Parse("${b}a\n---\nb${/b}"));

        Assert.Equal(3, lines.Count);
        Assert.True(Assert.Single(lines[1]).Separator);
        Assert.True(Assert.Single(lines[2]).Bold);
    }

    [Fact]
    public void SplitLines_KeepsTheEmptyLinesOfACodeBlock()
    {
        var lines = TextFormat.SplitLines(TextFormat.Parse("a\n${code}\n\nx\n\n${/code}\n\nb"));

        Assert.Equal(["a", "", "x", "", "", "b"], lines.Select(line => string.Join("|", line.Select(run => run.Text))));
        Assert.Equal([false, true, true, true, false, false], lines.Select(line => line.Any(run => run.Code == FormatCode.Block)));
    }

    [Fact]
    public void Strip_LeavesCodeAsTyped()
        => Assert.Equal("a\n${b}x${/b}\nb", TextFormat.Strip("a\n${code}\n${b}x${/b}\n${/code}\nb"));

    [Fact]
    public void Strip_LeavesTheShownText()
        => Assert.Equal("H2O is ${b}water", TextFormat.Strip("H${sub}2${/sub}O ${c:blue}is${/c} ${b}water"));
}