namespace Notes.Droid.Formatting;

/// <summary>
///     The room of a table whose cells have borders, in characters.
/// </summary>
/// <param name="Columns">The width of the whole table.</param>
/// <param name="Gap">What a column takes besides its text: the space on both sides of it, and the line after it.</param>
/// <param name="TickWidth">How wide a tick box is: it comes from another font.</param>
public readonly record struct TableRoom(double Columns, double Gap, double TickWidth);

/// <summary>
///     A cell to draw.
/// </summary>
/// <param name="Columns">How many columns it takes.</param>
/// <param name="Continues">It is merged with the cell below it, so there is no line between them.</param>
/// <param name="Address">What a tap on the cell opens, when it has one link and shows all of it.</param>
public sealed record FittedCell
(
    List<FormatRun> Runs,
    int             Column,
    int             Columns,
    TableAlign      Align,
    bool            IsHeader,
    bool            Continues,
    string?         Address
);

/// <param name="Line">A line across the table above the row.</param>
/// <param name="Stripe">Tinted in a table with stripes.</param>
public sealed record FittedRow(bool Line, bool Stripe, List<FittedCell> Cells);

/// <summary>
///     A table with borders, for the widgets: the cells of its rows, and how wide its columns are. It is as wide as its room, or as its cells with the option fit.
///     When it is too wide, long texts wrap with the option wrap; otherwise they are cut, because a widget can't scroll sideways. The last columns are left out when all are as narrow
///     as they can be, and a column with "…" follows. Of a merged cell the first row has the text, and the rows below have an empty cell without a line above it.
/// </summary>
/// <param name="Widths">The columns' widths with their gaps, in characters.</param>
public sealed record FittedTable(FormatTable Table, IReadOnlyList<double> Widths, List<FittedRow> Rows)
{
    // Texts that wrap: cells with up to this many characters stay on one line, and words of up to LongestWord characters aren't broken, unless the columns don't fit otherwise. As in the SPA.
    private const int Short       = 10;
    private const int LongestWord = 20;

    /// <param name="values">The values of the note's variables by name, in lower case.</param>
    public static FittedTable Create(FormatTable table, IReadOnlyDictionary<string, double> values, ResolveTexts texts, TableRoom room)
    {
        var results = TableFormat.Calculate(table, values);
        var cells   = table.Rows.Select((row, index) => row.Cells.Select((cell, column) => ReadCell(cell, results, texts, room, table.IsHeader(index, column))).ToList()).ToList();
        var columns = Math.Max(room.Columns, TableMeasure.LeastWidth + room.Gap);
        var (natural, least) = TableMeasure.MeasureColumns(cells,
                                                           table.Merges,
                                                           room.Gap,
                                                           table.Options.Wrap
                                                               ? LeastOfWrapped
                                                               : TableMeasure.LeastOfCut);

        // Before a column is left out, words are broken
        if (table.Options.Wrap && least.Sum() + room.Gap * least.Length > columns)
            (natural, least) = TableMeasure.MeasureColumns(cells, table.Merges, room.Gap, TableMeasure.LeastOfCut);

        var widths = TableMeasure.FitColumns(natural, least, columns, room.Gap, TableMeasure.More.Length + room.Gap).ConvertAll(width => width + room.Gap);
        var shown  = widths.Count;
        if (shown < natural.Length)
            widths.Add(TableMeasure.More.Length + room.Gap);

        var sum = widths.Sum();
        if (!table.Options.Fit && sum < columns)
            widths = widths.ConvertAll(width => width * columns / sum);

        return new(table, widths, CreateRows(table, cells, widths, shown, room));
    }

    private static List<FittedRow> CreateRows(FormatTable table, List<List<TableCell>> cells, List<double> widths, int shown, TableRoom room)
    {
        var places = TableFormat.PlacesOf(table.Merges);
        var rows   = new List<FittedRow>();
        var stripe = true;
        for (var index = 0; index < cells.Count; index++)
        {
            var row    = new List<FittedCell>();
            var joined = false;
            for (var column = 0; column < shown;)
            {
                var merge = places.GetValueOrDefault((index, column));
                var span  = Math.Min(merge?.Columns ?? 1, shown - column);
                joined |= merge is not null && index > merge.Row;

                // The place of a merged cell in the rows below its first one is empty
                var cell = column < cells[index].Count
                               ? cells[index][column]
                               : new([], 0, false);

                var fitting = table.Options.Wrap
                                  ? cell
                                  : TableMeasure.CutCell(cell, widths.GetRange(column, span).Sum() - room.Gap, room.TickWidth);

                row.Add(new(fitting.Runs,
                            column,
                            span,
                            table.AlignOf(column),
                            table.IsHeader(index, column),
                            merge is not null && index < merge.Row + merge.Rows - 1,
                            ReferenceEquals(fitting, cell)
                                ? FindAddress(cell)
                                : null));

                column += span;
            }

            if (shown < widths.Count)
                row.Add(new(index == 0
                                ? [new() { Text = TableMeasure.More }]
                                : [],
                            shown,
                            1,
                            TableAlign.Left,
                            table.IsHeader(index, shown),
                            false,
                            null));

            // The header isn't one of the stripes, and rows that a merged cell joins are one
            if (!joined && !(table.Header && index == 0))
                stripe = !stripe;

            rows.Add(new(table.Rows[index].Line, stripe && !(table.Header && index == 0), row));
        }

        return rows;
    }

    // Two links in a cell can't be told apart by a tap
    private static string? FindAddress(TableCell cell)
        => cell.Runs.Where(run => run.Link is not null).Select(run => run.Link).Distinct().ToList() is [{} address]
               ? address
               : null;

    private static TableCell ReadCell(List<FormatRun> cell, Dictionary<FormatRun, double?> results, ResolveTexts texts, TableRoom room, bool isHeader)
    {
        var runs = TextFormat.AddHosts(cell.Select(run => texts.ShowCell(run, results, isHeader)).Where(run => run.Text.Length > 0));
        return TableMeasure.CreateCell(cell, results, runs, runs.Sum(run => TableMeasure.Measure(run, room.TickWidth)));
    }

    private static int LeastOfWrapped(TableCell cell)
        => cell.Width <= Short
               ? TableMeasure.WidthOf(cell)
               : cell.IsNumber
                   ? TableMeasure.LeastOfCut(cell)
                   : Math.Min(string.Concat(cell.Runs.Select(run => run.Text)).Split(' ').Max(word => TableMeasure.Measure(word)), LongestWord);
}