using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Notes.Droid.Formatting;

public enum TableLook
{
    Grid,
    Rows,
    Stripes
}

public enum TableAlign
{
    Left,
    Center,
    Right
}

/// <param name="Fit">Only as wide as its cells; otherwise a table takes up the whole width.</param>
/// <param name="Wrap">Long texts wrap; otherwise a table that is too wide scrolls.</param>
/// <param name="Sortable">A click on a header sorts the rows.</param>
public sealed record TableOptions(TableLook Look, bool Fit, bool Wrap, bool Sortable);

/// <param name="Line">A line across the table above the row.</param>
public sealed record TableRow(bool Line, List<List<FormatRun>> Cells);

/// <summary>
///     A merged cell: the one at <paramref name="Row" /> and <paramref name="Column" />, with the cells that it covers to the right and below.
/// </summary>
public sealed record TableMerge(int Row, int Column, int Rows, int Columns)
{
    /// <summary>
    ///     Whether a place in it is covered, and not the cell itself.
    /// </summary>
    public bool Covers(int row, int column)
        => row != Row || column != Column;
}

/// <summary>
///     A table to draw. Rows may have fewer cells than the table has columns.
/// </summary>
/// <param name="Header">The first row is the header.</param>
/// <param name="HeaderColumn">The first column is a header.</param>
/// <param name="Aligns">Columns after the last one are on the left.</param>
/// <param name="Merges">The merged cells. The ones that they cover are empty.</param>
public sealed record FormatTable
(
    TableOptions              Options,
    bool                      Header,
    bool                      HeaderColumn,
    IReadOnlyList<TableAlign> Aligns,
    List<TableRow>            Rows,
    IReadOnlyList<TableMerge> Merges
)
{
    public bool IsHeader(int row, int column)
        => Header && row == 0 || HeaderColumn && column == 0;

    public TableAlign AlignOf(int column)
        => column < Aligns.Count
               ? Aligns[column]
               : TableAlign.Left;
}

/// <summary>
///     The lines between <c>${table}</c> and <c>${/table}</c>: a line per row, with | between the cells and \| for a pipe in one. Pipes at both ends of a row are a frame around it.
///     A line of hyphens below the first row makes that row the header, and as the first line it says that there is none. Its colons align the columns (:---: center, ---: right).
///     Every other line of hyphens is a line across the table, above the row after it. Blank lines don't count.
///     Two pipes right after the first cell of the first row (a || b | c) make the first column a header too. The other rows may have them there as well; elsewhere they are an empty cell.
///     A cell that is only &lt; is merged with the one on its left, and one that is only ^ with the one above (see FindMerges). \&lt; and \^ are the characters.
///     A port of the SPA's <c>Notes.Client/src/utils/tableFormat.ts</c>: both are checked against <c>textFormat.cases.json</c> (<c>Notes.API.Tests</c> links this file).
/// </summary>
public static partial class TableFormat
{
    /// <summary>
    ///     The most columns a table can have. The text may be another user's: 100 000 pipes would be as many cells in one row.
    /// </summary>
    public const int MaxColumns = 50;

    #region Reading
    /// <summary>
    ///     Where a row and its cells are in the text, the cells without the spaces around them.
    /// </summary>
    internal sealed record RowSource(bool Line, List<(int Start, int End)> Cells);

    /// <summary>
    ///     Where the rows and the cells of a table are in its text.
    /// </summary>
    internal sealed record Source(bool Header, bool HeaderColumn, IReadOnlyList<TableAlign> Aligns, List<RowSource> Rows, IReadOnlyList<TableMerge> Merges);

    /// <summary>
    ///     The options of a table's opening tag, in any order; null when one is unknown, or says the opposite of another.
    /// </summary>
    /// <param name="value">What follows the tag's name; null when nothing does.</param>
    internal static TableOptions? ReadOptions(string? value)
    {
        TableLook? look     = null;
        bool?      fit      = null;
        bool?      wrap     = null;
        var        sortable = false;
        foreach (var part in value?.Split('/') ?? [])
            switch (Calc.TrimSpaces(part).ToLowerInvariant())
            {
                case "grid" when look is null:
                    look = TableLook.Grid;
                    break;
                case "rows" when look is null:
                    look = TableLook.Rows;
                    break;
                case "stripes" when look is null:
                    look = TableLook.Stripes;
                    break;
                case "full" when fit is null:
                    fit = false;
                    break;
                case "fit" when fit is null:
                    fit = true;
                    break;
                case "scroll" when wrap is null:
                    wrap = false;
                    break;
                case "wrap" when wrap is null:
                    wrap = true;
                    break;
                case "sortable" when !sortable:
                    sortable = true;
                    break;
                default:
                    return null;
            }

        return new(look ?? TableLook.Grid, fit ?? false, wrap ?? false, sortable);
    }

    private static bool IsSpace(char c)
        => c is ' ' or '\t' or '\u00A0';

    /// <summary>
    ///     The line around a tag that has it for itself, apart from spaces; null when there is something else on it.
    /// </summary>
    internal static (int Start, int End)? LineAround(string text, int start, int end)
    {
        while (start > 0 && IsSpace(text[start - 1]))
            start--;

        while (end < text.Length && IsSpace(text[end]))
            end++;

        return (start == 0 || text[start - 1] == '\n') && (end == text.Length || text[end] == '\n')
                   ? (start, end)
                   : null;
    }

    // The cells of a line, without the spaces around them; null when there are far too many. A pipe is text in the raw places; those before the line are passed over from next on.
    private static List<(int Start, int End)>? ReadCells(string text, int lineStart, int lineEnd, List<(int Start, int End)> raw, int next)
    {
        var cuts = new List<int>();
        for (var position = lineStart; position < lineEnd; position++)
        {
            while (next < raw.Count && raw[next].End <= position)
                next++;

            if (next < raw.Count && raw[next].Start <= position)
                position = raw[next].End - 1;
            else if (text[position] == '\\' && position + 1 < text.Length && text[position + 1] == '|')
                position++;
            else if (text[position] == '|')
            {
                cuts.Add(position);
                if (cuts.Count > MaxColumns + 2)
                    return null;
            }
        }

        cuts.Add(lineEnd);
        var cells = new List<(int Start, int End)>();
        var from  = lineStart;
        foreach (var cut in cuts)
        {
            var (start, end) = (from, cut);
            while (start < end && IsSpace(text[start]))
                start++;

            while (end > start && IsSpace(text[end - 1]))
                end--;

            cells.Add((start, end));
            from = cut + 1;
        }

        // The pipes at both ends are a frame only together, so "| 5" starts with an empty cell
        if (cells.Count > 2 && cells[0].Start == cells[0].End && cells[^1].Start == cells[^1].End)
            cells = cells[1..^1];

        return cells;
    }

    // Whether there are two pipes after the first cell, with a cell after them. They were read as an empty cell.
    private static bool HasHeaderLine(string text, List<(int Start, int End)> cells)
        => cells.Count > 2 && cells[1].Start == cells[1].End && text[cells[1].Start - 1] == '|' && text[cells[1].Start] == '|';

    // The sides that a line of hyphens gives the columns; null when the line is something else
    private static List<TableAlign>? ReadRuler(string text, int lineStart, int lineEnd)
    {
        if (text.AsSpan(lineStart, lineEnd - lineStart).ContainsAnyExcept("-:| \t\u00A0") || ReadCells(text, lineStart, lineEnd, [], 0) is not {} cells)
            return null;

        if (HasHeaderLine(text, cells))
            cells.RemoveAt(1);

        if (cells.Count > MaxColumns)
            return null;

        var aligns = new List<TableAlign>();
        foreach (var (start, end) in cells)
        {
            var part = text.AsSpan(start, end - start);
            if (!RulerPattern().IsMatch(part))
                return null;

            aligns.Add(part[^1] != ':'
                           ? TableAlign.Left
                           : part[0] == ':'
                               ? TableAlign.Center
                               : TableAlign.Right);
        }

        while (aligns.Count > 0 && aligns[^1] == TableAlign.Left)
            aligns.RemoveAt(aligns.Count - 1);

        return aligns;
    }

    /// <summary>
    ///     Reads the lines from <paramref name="start" /> up to <paramref name="end" />, the start of the closing tag's line; null when they are no table: no row, or too many columns.
    /// </summary>
    /// <param name="raw">Where a pipe is text: the code and the tags in these lines, in order. None of them goes over a line break.</param>
    internal static Source? Read(string text, int start, int end, List<(int Start, int End)> raw)
    {
        var               rows         = new List<RowSource>();
        List<TableAlign>? aligns       = null;
        var               header       = false;
        var               headerColumn = false;
        var               isAcross     = false;
        var               next         = 0;
        while (start < end)
        {
            var lineStart = start;
            var lineEnd   = text.IndexOf('\n', lineStart);
            start = lineEnd + 1;
            while (next < raw.Count && raw[next].End <= lineStart)
                next++;

            if (ReadCells(text, lineStart, lineEnd, raw, next) is not {} cells)
                return null;

            if (cells.Count == 1 && cells[0].Start == cells[0].End && !text.AsSpan(lineStart, lineEnd - lineStart).Contains('|'))
                continue;

            if (ReadRuler(text, lineStart, lineEnd) is not {} ruler)
            {
                if (HasHeaderLine(text, cells))
                {
                    headerColumn |= rows.Count == 0;
                    if (headerColumn)
                        cells.RemoveAt(1);
                }

                if (cells.Count > MaxColumns)
                    return null;

                rows.Add(new(isAcross
                          && rows.Count
                           > (header
                                  ? 1
                                  : 0),
                             cells));

                isAcross = false;
            }
            else if (aligns is null && rows.Count <= 1)
            {
                header = rows.Count == 1;
                aligns = ruler;
            }
            else
                isAcross = true;
        }

        return rows.Count == 0
                   ? null
                   : new(header, headerColumn, aligns ?? [], rows, FindMerges(text, rows, header));
    }

    /// <summary>
    ///     Whether a character that is a cell of its own merges it with another cell, where there is one.
    /// </summary>
    internal static bool IsMark(char c)
        => c is '<' or '^';

    // The merged cells: a cell with < after it in its row, and rows below that have ^ under it and < or ^ under the rest. Neither the end of the header nor a line across is inside one.
    // A mark that belongs to none is text.
    private static List<TableMerge> FindMerges(string text, List<RowSource> rows, bool header)
    {
        var merges = new List<TableMerge>();
        for (var row = 0; row < rows.Count; row++)

            // An empty cell at the end of a row can be left out, and still be merged with the one below
        for (var column = 0;
             column
           < Math.Max(rows[row].Cells.Count,
                      row + 1 < rows.Count
                          ? rows[row + 1].Cells.Count
                          : 0);
             column++)
        {
            if (MarkAt(row, column) is not null)
                continue;

            var columns = 1;
            while (MarkAt(row, column + columns) == '<')
                columns++;

            var height = 1;
            while (row + height < rows.Count && !rows[row + height].Line && !(header && row == 0) && IsBelow(row + height, column, columns))
                height++;

            if (height * columns > 1)
                merges.Add(new(row, column, height, columns));
        }

        return merges;

        char? MarkAt(int row, int column)
            => column < rows[row].Cells.Count && rows[row].Cells[column] is var (start, end) && end - start == 1 && IsMark(text[start])
                   ? text[start]
                   : null;

        bool IsBelow(int row, int column, int columns)
        {
            if (MarkAt(row, column) != '^')
                return false;

            for (var index = 1; index < columns; index++)
                if (MarkAt(row, column + index) is null)
                    return false;

            return true;
        }
    }

    /// <summary>
    ///     The merged cells by the places that belong to them.
    /// </summary>
    internal static Dictionary<(int Row, int Column), TableMerge> PlacesOf(IReadOnlyList<TableMerge> merges)
    {
        var places = new Dictionary<(int Row, int Column), TableMerge>();
        foreach (var merge in merges)
            for (var row = merge.Row; row < merge.Row + merge.Rows; row++)
            for (var column = merge.Column; column < merge.Column + merge.Columns; column++)
                places[(row, column)] = merge;

        return places;
    }

    [GeneratedRegex(@"^:?-{3,}:?\z")]
    private static partial Regex RulerPattern();
    #endregion

    #region Calculating
    // The sign of a currency: spelled out, because the Unicode classes differ between JavaScript and .NET
    private const string Currency = @"[$\u00A2-\u00A5\u0E3F\u20A0-\u20CF\uFF04\uFFE0\uFFE1\uFFE5\uFFE6]";
    private const string Sign     = @"[-+\u2212]?";
    private const string Space    = @"[ \t\u00A0\u2009\u202F]";

    // What a unit doesn't start with: a digit, a space or a punctuation mark. So "12.29." and "5-6" aren't numbers with a unit.
    private const string UnitStart = @"[^0-9 \t\u00A0\u2009\u202F.,:;!?+*/=<>()[\]|\\_~^#&\u2010-\u2015\u2212-]";
    private const string UnitPart  = @"[^0-9 \t\u00A0\u2009\u202F]";

    // One word, with digits only in square and cubic measures: "2x5" isn't 2
    private const string Unit = $"(?:{UnitStart}{UnitPart}{{0,9}}|(?:{UnitStart}{UnitPart}{{0,6}})?[kcdm]?m[23])";

    // A number as people write it: a point or a comma before the decimals, spaces between thousands, a currency or a unit, and a sign on either side of the currency
    [GeneratedRegex($@"^(?:({Sign}){Currency}{Space}?)?({Sign})((?:[0-9]{{1,3}}(?:{Space}[0-9]{{3}})+|[0-9]+)(?:[.,][0-9]+)?|[.,][0-9]+){Space}*{Unit}?\z")]
    private static partial Regex NumberPattern();

    [GeneratedRegex($"^(?:{Sign}{Currency}{Space}?)?{Sign}[.,]?[0-9]")]
    private static partial Regex StartsAsNumberPattern();

    // Dates, times and ordinals ("29. december", "1.") are text
    [GeneratedRegex(@"^(?:[0-9]{1,4}([-./]) ?[0-9]{1,2}\1 ?[0-9]{1,4}(?![0-9])|[0-9]{1,2}\. ?[0-9]{1,2}\.(?![0-9])|[0-9]{1,2}:[0-9]{2}(?![0-9])|[0-9]+\.(?: ?[^0-9 ]|\z))")]
    private static partial Regex DateOrTimePattern();

    /// <summary>
    ///     The number that a cell's text stands for; null when it isn't one.
    /// </summary>
    public static double? ReadNumber(string text)
    {
        var match = NumberPattern().Match(text);
        if (!match.Success || match.Groups[1].Length > 0 && match.Groups[2].Length > 0)
            return null;

        var digits = new StringBuilder();
        foreach (var c in match.Groups[3].Value)
            if (c is >= '0' and <= '9')
                digits.Append(c);
            else if (c is '.' or ',')
                digits.Append('.');

        var value = double.Parse(digits.ToString(), CultureInfo.InvariantCulture);

        // Adding zero turns -0 into 0
        return (match.Groups[1].Value + match.Groups[2].Value is "" or "+"
                    ? value
                    : -value)
             + 0.0;
    }

    /// <summary>
    ///     The results of the calculations in a table's cells, by their runs; null for one that fails.
    ///     <c>[Price]</c> is the row's cell in the column with that header, and <c>[2]</c> the one in the second column. An empty cell is 0.
    ///     A merged cell is the cell of all its places.
    ///     <c>above</c> and <c>left</c> are the numbers above the cell, up to the next line across, or left of it, without the headers. A merged cell counts once, in its first
    ///     row and column. Text is left out; something that looks like a number but can't be read as one fails.
    /// </summary>
    /// <param name="variables">The values of the note's variables by name, in lower case.</param>
    public static Dictionary<FormatRun, double?> Calculate(FormatTable table, IReadOnlyDictionary<string, double> variables)
        => new Calculator(table, variables).Calculate();

    // Lower case one character at a time, as the SPA does it
    private static string FoldName(string name)
        => string.Concat(name.Select(char.ToLowerInvariant));

    private sealed record CellValue(string Text, bool Failed, double? Number);

    private sealed class Calculator
    {
        private readonly int                                 columns;
        private readonly Dictionary<int, ColumnAbove>        columnsAbove = [];
        private readonly int                                 firstRow;
        private readonly Dictionary<(int, int), TableMerge>  merges;
        private readonly Dictionary<string, int>             names   = new(StringComparer.Ordinal);
        private readonly Dictionary<FormatRun, double?>      results = new(ReferenceEqualityComparer.Instance);
        private readonly FormatTable                         table;
        private readonly Dictionary<(int, int), CellValue?>  values = [];
        private readonly IReadOnlyDictionary<string, double> variables;

        public Calculator(FormatTable table, IReadOnlyDictionary<string, double> variables)
        {
            this.table     = table;
            this.variables = variables;
            columns        = table.Rows.Max(row => row.Cells.Count);
            merges         = PlacesOf(table.Merges);
            if (!table.Header)
                return;

            // The first of two columns with the same name counts
            firstRow = 1;
            for (var column = 0; column < table.Rows[0].Cells.Count; column++)
            {
                var name = FoldName(Calc.TrimSpaces(string.Concat(table.Rows[0].Cells[column].Where(run => run.Tick is null).Select(run => run.Text))));
                if (name.Length > 0)
                    names.TryAdd(name, column);
            }
        }

        // From the top, so the cells above are done and nothing nests deeper than a row
        public Dictionary<FormatRun, double?> Calculate()
        {
            for (var row = 0; row < table.Rows.Count; row++)
            for (var column = 0; column < table.Rows[row].Cells.Count; column++)
                if (table.Rows[row].Cells[column].Exists(run => run.Calc is not null))
                    ValueOf(row, column);

            return results;
        }

        // Null while the cell is being calculated: one that needs its own result fails
        private CellValue? ValueOf(int row, int column)
        {
            if (values.TryGetValue((row, column), out var known))
                return known;

            values[(row, column)] = null;
            var cells  = new Cells(this, row, column);
            var shown  = new StringBuilder();
            var failed = false;
            foreach (var run in column < table.Rows[row].Cells.Count
                                    ? table.Rows[row].Cells[column]
                                    : [])
            {
                if (run.Calc is not {} calc)
                {
                    if (run.Tick is null)
                        shown.Append(run.Text);

                    continue;
                }

                var result = Calc.Calculate(calc, variables, cells);
                results[run] =  result;
                failed       |= result is null && run.Fallback is null;
                shown.Append(result is {} number
                                 ? Calc.FormatNumber(number, ".", 10)
                                 : run.Fallback);
            }

            var text = Calc.TrimSpaces(shown.ToString());
            return values[(row, column)] = new(text,
                                               failed,
                                               failed
                                                   ? null
                                                   : ReadNumber(text));
        }

        private double? NumberOf(int row, string name)
        {
            if (!names.TryGetValue(FoldName(name), out var column))
                column = name.Length is 1 or 2 && name.All(char.IsAsciiDigit)
                             ? int.Parse(name, CultureInfo.InvariantCulture) - 1
                             : -1;

            if (column < 0 || column >= columns)
                return null;

            var value = merges.TryGetValue((row, column), out var merge)
                            ? ValueOf(merge.Row, merge.Column)
                            : ValueOf(row, column);

            return value switch
            {
                { Failed: false, Text: "" } => 0,
                _                           => value?.Number
            };
        }

        // Adds the cell's number, if it has one; false when it should have one but can't be read
        private bool Collect(List<double> numbers, int row, int column)
        {
            var value = ValueOf(row, column);
            if (value?.Number is not {} number)
                return value is { Failed: false } && (!StartsAsNumberPattern().IsMatch(value.Text) || DateOrTimePattern().IsMatch(value.Text));

            numbers.Add(number);
            return true;
        }

        // The rows above are done, so each column is read once from the top: thousands of totals below each other would take seconds otherwise
        private List<double>? NumbersAbove(int row, int column)
        {
            if (!columnsAbove.TryGetValue(column, out var above))
                columnsAbove[column] = above = new() { Next = firstRow };

            for (; above.Next < row; above.Next++)
            {
                if (table.Rows[above.Next].Line)
                {
                    above.Numbers = [];
                    above.Failed  = false;
                }

                above.Failed = !Collect(above.Numbers, above.Next, column) || above.Failed;
            }

            return above.Failed
                       ? null
                       : above.Numbers;
        }

        private List<double>? NumbersLeft(int row, int column)
        {
            var numbers = new List<double>();
            for (var index = table.HeaderColumn
                                 ? 1
                                 : 0;
                 index < column;
                 index++)
                if (!Collect(numbers, row, index))
                    return null;

            return numbers;
        }

        // The numbers of a column from the last line across up to the row Next, and whether one of the cells can't be read
        private sealed class ColumnAbove
        {
            public int Next { get; set; }

            public List<double> Numbers { get; set; } = [];

            public bool Failed { get; set; }
        }

        private sealed class Cells(Calculator calculator, int row, int column) : ICalcCells
        {
            private readonly Dictionary<CalcRange, List<double>?> ranges = [];

            public double? Cell(string name)
                => calculator.NumberOf(row, name);

            public List<double>? Range(CalcRange range)
            {
                if (!ranges.TryGetValue(range, out var numbers))
                    ranges[range] = numbers = range == CalcRange.Above
                                                  ? calculator.NumbersAbove(row, column)
                                                  : calculator.NumbersLeft(row, column);

                return numbers;
            }
        }
    }
    #endregion
}