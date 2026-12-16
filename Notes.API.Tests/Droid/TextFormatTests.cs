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
                                                                                           object? (p) => p.Value.ValueKind switch
                                                                                           {
                                                                                               JsonValueKind.Array => JsonSerializer.Serialize(p.Value.EnumerateArray().Select(e => e.GetString())),
                                                                                               JsonValueKind.Object => JsonSerializer.Serialize(new SortedDictionary<string, string>(p.Value
                                                                                                                                                   .EnumerateObject()
                                                                                                                                                   .ToDictionary(q => q.Name, q => q.Value.ToString()))),
                                                                                               _ => p.Value.ToString()
                                                                                           })));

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

        if (run.Slider is {} slider)
            properties["slider"] = JsonSerializer.Serialize(new SortedDictionary<string, string>
            {
                ["name"]  = slider.Name,
                ["min"]   = slider.Min.ToString(CultureInfo.InvariantCulture),
                ["value"] = slider.Value.ToString(CultureInfo.InvariantCulture),
                ["max"]   = slider.Max.ToString(CultureInfo.InvariantCulture),
                ["step"]  = slider.Step.ToString(CultureInfo.InvariantCulture)
            });

        if (run.Calc is {} calc)
            properties["calc"] = calc;

        if (run.Fallback is {} fallback)
            properties["fallback"] = fallback;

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

    [Theory]
    [InlineData("${slider:x/1/5/10/0.25}adag (dkg)${/slider}\n${calc:200/5*x}g por\n${calc:4.7/5*x}dl víz", "200g por\n4,7dl víz")]
    [InlineData("a\n${slider:x/1/5/10}", "a")]
    [InlineData("a\n${slider:x/1/5/10}\nb", "a\nb")]
    [InlineData("a ${slider:x/1/5/10} b", "a  b")]
    [InlineData("${slider:x/1/5/10}\n\nb", "\nb")]
    [InlineData("${slider:x/1/5/10}", "")]
    [InlineData("${calc:x/2}", "2,5")]
    [InlineData("${calc:1/0}fb${/calc} ${calc:1/0} ${calc:y}", "fb ERR ERR")]
    [InlineData("${calc:1/0}${/calc}!", "!")]
    public void Resolve_HidesSlidersAndCalculates(string text, string expected)
    {
        var runs = TextFormat.Resolve(TextFormat.Parse(text), new Dictionary<string, double> { ["x"] = 5 }, ",", "ERR");

        Assert.Equal(expected, string.Concat(runs.Select(run => run.Text)));
        Assert.All(runs, run => Assert.True(run is { Slider: null, Calc: null, Fallback: null }));
    }

    [Theory]
    [InlineData("${slider:x/1/2/3}", true)]
    [InlineData("${SLIDER:x/1/2/3}Label${/slider}", true)]
    [InlineData("${slider:x/1/2/3} ", false)]
    [InlineData("a${slider:x/1/2/3}", false)]
    [InlineData("${slider:x/3/2/1}", false)]
    [InlineData("${calc:1}", false)]
    [InlineData("", false)]
    public void IsSliderOnly_TakesASliderAlone(string text, bool expected)
        => Assert.Equal(expected, TextFormat.IsSliderOnly(text));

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
    public void FindSliders_TakesTheFirstOfEachName()
    {
        var sliders = TextFormat.FindSliders(["${code}${slider:x/0/0/1}${/code}", "${slider:X/1/2/3}", "${slider:x/4/5/6} ${slider:y/0/1/2/0.5}", "plain"]);

        Assert.Equal(["x", "y"], sliders.Keys.Order());
        Assert.Equal(new("x", 1, 2, 3, 1), sliders["x"]);
        Assert.Equal(new("y", 0, 1, 2, 0.5), sliders["y"]);
    }

    [Fact]
    public void Resolve_KeepsTheLinesOfACodeBlock()
    {
        var lines = TextFormat.SplitLines(TextFormat.Resolve(TextFormat.Parse("${slider:x/1/5/10}\n${code}\n${calc:x}\n${/code}"),
                                                             new Dictionary<string, double> { ["x"] = 5 },
                                                             ".",
                                                             "ERR"));

        Assert.Equal(["${calc:x}"], lines.Select(line => string.Join("|", line.Select(run => run.Text))));
        Assert.Equal(FormatCode.Block, Assert.Single(lines[0]).Code);
    }

    [Fact]
    public void Resolve_KeepsTheStyleOfACalculation()
    {
        var run = Assert.Single(TextFormat.Resolve(TextFormat.Parse("${b}${calc:2*3}${/b}"), new Dictionary<string, double>(), ".", "ERR"));

        Assert.Equal("6", run.Text);
        Assert.True(run.Bold);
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