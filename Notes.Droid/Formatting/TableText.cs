namespace Notes.Droid.Formatting;

/// <summary>
///     The room a line of text has in a font whose characters are all equally wide.
/// </summary>
/// <param name="Columns">How many characters fit on a line.</param>
/// <param name="TickWidth">How wide a tick box is, in characters: it comes from another font.</param>
public readonly record struct LineRoom(int Columns, double TickWidth)
{
    /// <summary>
    ///     For texts that aren't drawn: every line fits.
    /// </summary>
    public static readonly LineRoom Unlimited = new(int.MaxValue, 1);
}

/// <summary>
///     A table as lines of text, for headlines and for tables that are too large for a widget to draw with borders (<see cref="FittedTable" />): its columns are lined up with
///     spaces, its headers are bold and a line across is a separator. A merged cell has the room of all its columns in its first row, and its place in the rows below is empty.
///     Long texts are cut.
/// </summary>
internal static class TableText
{
    // The spaces between two columns
    private const int Gap = 2;

    // A tick box and the space after it
    private const double TickRoom = 2;

    // The "…" after the first row when columns were left out, with a space before it
    private const int MoreWidth = 2;

    /// <param name="values">The values of the note's variables by name, in lower case.</param>
    /// <returns>The table's lines, with line breaks between them.</returns>
    public static List<FormatRun> Draw(FormatTable table, IReadOnlyDictionary<string, double> values, ResolveTexts texts, LineRoom room)
    {
        var results = TableFormat.Calculate(table, values);
        var rows = table.Rows.Select((row, index) => row.Cells.Select((cell, column) => ReadCell(cell, results, texts, room, table.IsHeader(index, column))).ToList())
                        .ToList();

        var spans = table.Merges.Where(merge => merge.Columns > 1).ToDictionary(merge => (merge.Row, merge.Column), merge => merge.Columns);
        var (widths, least) = TableMeasure.MeasureColumns(rows, table.Merges, Gap, TableMeasure.LeastOfCut);

        // There is no gap after the last column
        var fitting = TableMeasure.FitColumns(widths, least, (double) Math.Max(room.Columns, TableMeasure.LeastWidth) + Gap, Gap, MoreWidth);
        var result  = new List<FormatRun>();
        for (var index = 0; index < rows.Count; index++)
        {
            if (index > 0)
                result.Add(new() { Text = "\n" });

            if (table.Rows[index].Line)
            {
                result.Add(new()
                {
                    Text      = "---",
                    Separator = true
                });

                result.Add(new() { Text = "\n" });
            }

            // The space before the next text, so none is left at the end of a line
            var space = 0d;
            var next  = 0;
            for (var column = 0; column < fitting.Count; column = next)
            {
                next = Math.Min(column + spans.GetValueOrDefault((index, column), 1), fitting.Count);
                var width = fitting.GetRange(column, next - column).Sum() + Gap * (next - column - 1);
                var cell = column < rows[index].Count
                               ? TableMeasure.CutCell(rows[index][column], width)
                               : new([], 0, false);

                var free = width - cell.Width;
                var before = table.AlignOf(column) switch
                {
                    TableAlign.Right  => free,
                    TableAlign.Center => Math.Floor(free / 2),
                    _                 => 0
                };

                if (cell.Runs.Count > 0)
                {
                    AddSpace(result, space + before);
                    result.AddRange(cell.Runs);
                    space = free - before + Gap;
                }
                else
                    space += width + Gap;
            }

            if (index == 0 && fitting.Count < widths.Length)
            {
                AddSpace(result, space - Gap + MoreWidth - 1);
                result.Add(new() { Text = TableMeasure.More });
            }
        }

        return result;
    }

    // The cell as shown. Other sizes would shift the columns after it, and only a whole line can be tapped, so there are neither sizes nor links.
    private static TableCell ReadCell(List<FormatRun> cell, Dictionary<FormatRun, double?> results, ResolveTexts texts, LineRoom room, bool isHeader)
    {
        var runs      = new List<FormatRun>();
        var width     = 0d;
        var afterTick = false;
        foreach (var run in cell)
        {
            var shown = texts.ShowCell(run, results, isHeader) with
            {
                Size = null,
                Link = null
            };

            if (run.Tick is not null)
            {
                runs.Add(shown);
                AddSpace(runs, TickRoom - room.TickWidth);
                width     += Math.Max(TickRoom, room.TickWidth);
                afterTick =  true;
                continue;
            }

            // The box has a space of its own
            if (afterTick && shown.Text.StartsWith(' '))
                shown = shown with { Text = shown.Text[1..] };

            afterTick = false;
            if (shown.Text.Length == 0)
                continue;

            runs.Add(shown);
            width += TableMeasure.Measure(shown);
        }

        return TableMeasure.CreateCell(cell, results, runs, width);
    }

    private static void AddSpace(List<FormatRun> runs, double width)
    {
        const double noise = 1e-6;
        var          whole = Math.Round(width);
        if (width < noise)
            return;

        runs.Add(Math.Abs(width - whole) < noise
                     ? new() { Text = new(' ', (int) whole) }
                     : new()
                     {
                         Text    = " ",
                         Stretch = width
                     });
    }
}