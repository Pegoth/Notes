using System.Diagnostics;
using Notes.Droid.Formatting;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The widgets' tables with borders: which cells they draw, and how wide (linked from Notes.Droid).
/// </summary>
public class FittedTableTests
{
    private static readonly ResolveTexts Texts = new(".", ",", "ERR", "LINK");

    // Every column takes two characters besides its text
    private static FittedTable Create(string rows, string options = "", double columns = 100, double tickWidth = 1)
        => FittedTable.Create(Assert.Single(TextFormat.Parse($"${{table{options}}}\n{rows}\n${{/table}}")).Table!,
                              new Dictionary<string, double> { ["x"] = 5 },
                              Texts,
                              new(columns, 2, tickWidth));

    private static string TextOf(FittedCell cell)
        => string.Concat(cell.Runs.Select(run => run.Text));

    // The rows as they look, with the columns that a cell takes and whether it goes on below
    private static string[] Rows(FittedTable fitted)
        => fitted.Rows.Select(row => (row.Line
                                          ? "--- "
                                          : "")
                                   + string.Join("|",
                                                 row.Cells.Select(cell => TextOf(cell)
                                                                        + (cell.Columns > 1
                                                                               ? $" <{cell.Columns}"
                                                                               : "")
                                                                        + (cell.Continues
                                                                               ? " v"
                                                                               : ""))))
                 .ToArray();

    // Before the first column is left out, all are as narrow as they can be. The "…" has a column too.
    [Theory]
    [InlineData(27, "a longer text|1234567|b", "13 7 1")]
    [InlineData(26, "a longer te…|1234567|b", "12 7 1")]
    [InlineData(19, "a lo…|1234567|b", "5 7 1")]
    [InlineData(18, "a longer text|…", "13 1")]
    [InlineData(3, "a…|…", "2 1")]
    public void Create_CutsTextsAndLeavesOutColumns(int columns, string row, string widths)
    {
        var fitted = Create("a longer text|1234567|b", ":fit", columns);

        Assert.Equal([row], Rows(fitted));
        Assert.Equal(widths, string.Join(' ', fitted.Widths.Select(width => width - 2)));
    }

    // A shared note's text may be made to be slow. The widgets draw larger tables than these as text.
    [Theory]
    [InlineData("a|b\n", 800)]
    [InlineData("a|<|<\n^|^|<\n", 250)]
    [InlineData("a very long text of many words | [x] é日本 ${b}b${/b}\n", 800)]
    public void Create_IsFastForLongTables(string part, int count)
    {
        var watch = Stopwatch.StartNew();
        Create(string.Concat(Enumerable.Repeat(part, count)).TrimEnd('\n'), ":wrap", 20);

        Assert.InRange(watch.ElapsedMilliseconds, 0, 1000);
    }

    [Fact]
    public void Create_FillsTheRoom()
    {
        Assert.Equal([20, 80], Create("ab|cdefghijklmnop").Widths.Select(width => Math.Round(width, 6)));
        Assert.Equal([4, 15], Create("ab|cdefghijklmno", ":fit").Widths);

        // The column with the "…" fills it too
        Assert.Equal(14, Create("abcdefgh|abcdefgh|abcdefgh", columns: 14).Widths.Sum(), 6);
    }

    [Fact]
    public void Create_KeepsLinksThatAreShownWhole()
    {
        var cells = Create("${l:https://a.hu/x}link${/l}|https://b.hu|${l:https://a.hu}a${/l} ${l:https://b.hu}b${/l}|c").Rows[0].Cells;

        Assert.Equal(["link (a.hu)", "https://b.hu", "a (a.hu) b (b.hu)", "c"], cells.Select(TextOf));
        Assert.Equal(["https://a.hu/x", "https://b.hu", null, null], cells.Select(cell => cell.Address));

        // The start of a site can look like another one, so it is left out as a whole
        var cut = Assert.Single(Create("${l:https://bank.hu.evil.example}My bank${/l}", ":fit", 20).Rows[0].Cells);
        Assert.Equal("My bank…", TextOf(cut));
        Assert.Null(cut.Address);
    }

    [Fact]
    public void Create_KeepsSizes()
    {
        var fitted = Create("${s:4}big${/s}|a[x]", ":fit", tickWidth: 1.5);

        Assert.Equal(4, fitted.Rows[0].Cells[0].Runs[0].Size);
        Assert.Equal([8, 5], fitted.Widths);
    }

    [Fact]
    public void Create_MarksHeadersAndAligns()
    {
        var fitted = Create("a || b | c\n--- | ---: | :---:\nd | e | f");

        Assert.Equal([[true, true, true], [true, false, false]], fitted.Rows.Select(row => row.Cells.Select(cell => cell.IsHeader)));
        Assert.Equal([[true, true, true], [true, false, false]], fitted.Rows.Select(row => row.Cells.Select(cell => cell.Runs[0].Bold)));
        Assert.Equal([TableAlign.Left, TableAlign.Right, TableAlign.Center], fitted.Rows[1].Cells.Select(cell => cell.Align));
    }

    [Fact]
    public void Create_MergesCells()
    {
        Assert.Equal(["Team|Quarter 1 <2", "Anna v|5|6", " v|1|2", "|all <2", "--- Sum||"], Rows(Create("Team | Quarter 1 | <\n---\nAnna | 5 | 6\n^ | 1 | 2\n^ | all | <\n---\nSum")));
        Assert.Equal(["a|b <2 v", "c| <2 v", "d| <2"], Rows(Create("a|b|<\nc|^|<\nd|^|<")));

        // Merged with columns that are left out
        Assert.Equal(["a long…|…", "1234567|"], Rows(Create("a longer text|<\n1234567|1234567", ":fit", 15)));
    }

    [Fact]
    public void Create_ShowsResultsAndTickBoxes()
        => Assert.Equal(["2|450|900|☐", "--- |n/a|900.0|☑ done"],
                        Rows(Create("---\n2 | 450 | ${calc:[1]*[2]} | [ ]\n---\n | ${calc:1/0}n/a${/calc} | ${calc:180*x:0.0} | [x] done")));

    [Fact]
    public void Create_TintsEverySecondRow()
    {
        Assert.Equal([false, false, true, false], Create("h\n---\na\nb\nc", ":stripes").Rows.Select(row => row.Stripe));

        // Rows that a merged cell joins are one stripe
        Assert.Equal([false, false, true, true, false], Create("a|b\n^|c\nd|e\n^|f\ng|h", ":stripes").Rows.Select(row => row.Stripe));
    }

    [Fact]
    public void Create_WrapsOnlyWithTheOption()
    {
        const string rows = "Paint|Two coats, the second one after a day of drying";
        Assert.Equal(["Paint|Two coats, the secon…"], Rows(Create(rows, ":fit", 30)));

        var fitted = Create(rows, ":fit/wrap", 30);
        Assert.Equal([rows], Rows(fitted));
        Assert.Equal([7, 23], fitted.Widths);

        // Short cells and words stay whole, until a column would be left out
        Assert.Equal([10, 9], Create("Item 123|a longer text", ":fit/wrap", 19).Widths);
        Assert.Equal([7, 7], Create("Item 123|a longerword", ":fit/wrap", 14).Widths);
    }

    [Fact]
    public void Resolve_KeepsTheTableOnALineOfItsOwn()
    {
        var lines = TextFormat.SplitLines(TextFormat.Resolve(TextFormat.Parse("above\n${table}\na|b\n${/table}\n\nbelow"),
                                                             new Dictionary<string, double>(),
                                                             Texts,
                                                             fit: table => FittedTable.Create(table, new Dictionary<string, double>(), Texts, new(20, 2, 1))));

        Assert.Equal(4, lines.Count);
        Assert.NotNull(Assert.Single(lines[1]).Fitted);
        Assert.Empty(lines[2]);
    }
}