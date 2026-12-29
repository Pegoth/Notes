using System.Diagnostics;
using Notes.Droid.Formatting;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The widgets' tables: lines of text whose columns are lined up (linked from Notes.Droid).
/// </summary>
public class TableTextTests
{
    private const string Shopping = """
                                    ${table}
                                    Item | Qty | Price | Total
                                    --- | :---: | ---: | ---:
                                    Milk | 2 | 450 | ${calc:[Qty]*[Price]}
                                    Bread rolls | 10 | 62.5 Ft | ${calc:[2]*[3]}
                                    ---
                                    Sum | | | ${calc:sum(above):#,##0.0}
                                    ${/table}
                                    """;

    private static readonly ResolveTexts Texts = new(".", ",", "ERR", "LINK");

    private static List<FormatRun> Resolve(string text, int columns = 100, double tickWidth = 2)
        => TextFormat.Resolve(TextFormat.Parse(text.ReplaceLineEndings("\n")), new Dictionary<string, double> { ["x"] = 5 }, Texts, new(columns, tickWidth));

    // The lines as they look: a space of an uneven width in < >
    private static string[] Lines(string text, int columns = 100, double tickWidth = 2)
        => string.Concat(Resolve(text, columns, tickWidth)
                            .Select(run => run.Stretch is {} width
                                               ? FormattableString.Invariant($"<{width:0.##}>")
                                               : run.Text))
                 .Split('\n');

    // The widest columns are cut first, the last ones are left out at the end
    [Theory]
    [InlineData(34, "Item         Qty    Price    Total")]
    [InlineData(33, "Item        Qty    Price    Total")]
    [InlineData(29, "Item    Qty    Price    Total")]
    [InlineData(28, "Item   Qty    Price    Total")]
    [InlineData(27, "Item         Qty    Price …")]
    [InlineData(21, "Item   Qty    Price …")]
    [InlineData(20, "Item         Qty …")]
    [InlineData(12, "Item   Qty …")]
    [InlineData(5, "It… …")]
    [InlineData(-3, "It… …")]
    public void Draw_FitsTheRoom(int columns, string header)
    {
        var lines = Lines(Shopping, columns);

        Assert.All(lines, line => Assert.InRange(line.Length, 0, Math.Max(columns, 5)));
        Assert.Equal(5, lines.Length);
        Assert.Equal(header, lines[0]);
    }

    // A shared note's text may be made to be slow
    [Theory]
    [InlineData("a|b\n")]
    [InlineData("|")]
    [InlineData("é")]
    [InlineData("[ ]")]
    [InlineData("a\n---\n")]
    [InlineData("a|<|<\n^|^|<\n")]
    public void Draw_IsFastForLongTables(string part)
    {
        var text  = "${table}\n" + string.Concat(Enumerable.Repeat(part, 100_000 / part.Length)) + "\n${/table}";
        var watch = Stopwatch.StartNew();
        Resolve(text, 30);

        Assert.InRange(watch.ElapsedMilliseconds, 0, 3000);
    }

    [Fact]
    public void Draw_CutsLongTexts()
        => Assert.Equal(["a long…   b", "x         a long…"], Lines("${table}\na long text|b\nx|a longer text\n${/table}", 17));

    [Fact]
    public void Draw_HasNoSizesAndLinksInCells()
    {
        var runs = Resolve("${table}\n${s:4}big${/s}|${l:https://a.hu}link${/l} https://b.hu\n${/table}");

        Assert.Equal("big  link https://b.hu", string.Concat(runs.Select(run => run.Text)));
        Assert.All(runs, run => Assert.True(run is { Size: null, Link: null }));
    }

    // A part of a number looks like another number
    [Fact]
    public void Draw_LeavesNumbersWhole()
    {
        Assert.Equal(["a long…  1234567", "b        1"], Lines("${table}\na longer text|1234567\nb|1\n${/table}", 16));
        Assert.Equal(["a lon…  1 234,50 Ft"], Lines("${table}\na longer text|1 234,50 Ft|a longer text\n${/table}", 21).Select(line => line.Replace(" …", "")));
        Assert.Equal(["12345678901…"], Lines("${table}\n12345678901234567890\n${/table}", 12));
        Assert.Equal(["1234567890…  a longer t…"], Lines("${table}\n12345678901234567890|a longer text\n${/table}", 24));
    }

    [Fact]
    public void Draw_LinesUpTheColumns()
        => Assert.Equal(["above", "Item         Qty    Price    Total", "Milk          2       450      900", "Bread rolls  10   62.5 Ft      625", "---", "Sum                        1,525.0", "below"],
                        Lines($"above\n{Shopping}\nbelow"));

    [Fact]
    public void Draw_LinesUpTickBoxes()
    {
        // The box and its space are two characters wide, and the space after it isn't added to them
        Assert.Equal(["☑<0.75>done  x", "☐<0.75>      y", "no box  z"], Lines("${table}\n[x] done|x\n[ ]|y\nno box|z\n${/table}", tickWidth: 1.25));
        Assert.Equal(["☑ done  x"], Lines("${table}\n[x]done|x\n${/table}", tickWidth: 1));
        Assert.Equal(["☑done  x", "abcdef  y"], Lines("${table}\n[x] done|x\nabcdef|y\n${/table}"));
    }

    [Fact]
    public void Draw_GivesMergedCellsTheRoomOfTheirColumns()
    {
        Assert.Equal(["Team  Quarter 1", "Anna  5  6       7", "      1  2       3", "Bela  all of it  4"],
                     Lines("${table}\nTeam | Quarter 1 | < |\n---\nAnna | 5 | 6 | 7\n^ | 1 | 2 | 3\nBela | all of it | < | 4\n${/table}").Select(line => line.TrimEnd()));

        // Aligned as its first column, and cut with it
        Assert.Equal(["a longer text  x", "1           2"], Lines("${table}\n---:|---:\na longer text|<|x\n1|2\n${/table}").Select(line => line.TrimEnd()));
        Assert.Equal(["a lon…", "1  2"], Lines("${table}\na longer text|<\n1|2\n${/table}", 6));

        // A number that is merged isn't cut either
        Assert.Equal(["1234567", "a  b"], Lines("${table}\n1234567|<\na|b\n${/table}", 7));
        Assert.All(Lines("${table}\nab|cd|ef\nx|a long text over two columns|<\n^|y|z\n${/table}", 12), line => Assert.InRange(line.Length, 0, 12));
    }

    [Fact]
    public void Draw_MarksTheHeaderColumnBold()
        => Assert.Equal(["a", "c"], Resolve("${table}\na || b\nc | d\n${/table}").Where(run => run.Bold).Select(run => run.Text));

    [Fact]
    public void Draw_MarksTheHeaderBold()
    {
        var runs = Resolve("${table}\na|${i}b${/i}\n---\nc|${b}d${/b}\n${/table}").Where(run => run.Text.Trim().Length > 0).ToList();

        Assert.Equal(["a", "b", "c", "d"], runs.Select(run => run.Text));
        Assert.Equal([true, true, false, true], runs.Select(run => run.Bold));
        Assert.True(runs[1].Italic);
    }

    [Fact]
    public void Draw_MeasuresSmallAndWideCharacters()
        => Assert.Equal(["m2<4.25>x", "日本  y", "e\u0301     z"], Lines("${table}\nm${pow}2${/pow}|x\n日本|y\ne\u0301|z\n${/table}"));

    [Fact]
    public void Draw_ShowsFallbacksAndErrors()
        => Assert.Equal(["ERR  n/a  LINK  10"], Lines("${table}\n${calc:1/0}|${calc:1/0}n/a${/calc}|${l:https://a.hu}b.hu${/l}|${calc:x*2}\n${/table}"));

    [Fact]
    public void SplitLines_KeepsALineAcrossOnALineOfItsOwn()
    {
        var lines = TextFormat.SplitLines(Resolve(Shopping));

        Assert.Equal(5, lines.Count);
        Assert.True(Assert.Single(lines[3]).Separator);
    }
}