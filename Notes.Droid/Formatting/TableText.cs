using System.Globalization;
using System.Text;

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
///     A table as lines of text, for the widgets, which can't draw one: its columns are lined up with spaces, its headers are bold and a line across is a separator.
///     A merged cell has the room of all its columns in its first row, and its place in the rows below is empty.
///     When it is too wide, the widest columns are cut first, and the last ones are left out when all are as narrow as they can be. Numbers aren't cut: a part of one looks like another number.
/// </summary>
internal static class TableText
{
    // The spaces between two columns
    private const int Gap = 2;

    // Columns aren't cut to fewer characters than this; when that isn't enough, the last ones are left out
    private const int LeastWidth = 5;

    // Longer numbers than this are cut like texts, so one of them doesn't take the whole width
    private const int LongestNumber = 16;

    // A tick box and the space after it
    private const double TickRoom = 2;

    // After the first row when columns were left out, with a space before it
    private const string More      = "…";
    private const int    MoreWidth = 2;

    /// <param name="values">The values of the note's variables by name, in lower case.</param>
    /// <returns>The table's lines, with line breaks between them.</returns>
    public static List<FormatRun> Draw(FormatTable table, IReadOnlyDictionary<string, double> values, ResolveTexts texts, LineRoom room)
    {
        var results = TableFormat.Calculate(table, values);
        var rows = table.Rows.Select((row, index) => row.Cells.Select((cell, column) => ReadCell(cell, results, texts, room, table.Header && index == 0 || table.HeaderColumn && column == 0)).ToList())
                        .ToList();

        // How many columns the merged cells take
        var spans  = table.Merges.Where(merge => merge.Columns > 1).ToDictionary(merge => (merge.Row, merge.Column), merge => merge.Columns);
        var widths = new int[rows.Max(row => row.Count)];
        var least  = new int[widths.Length];
        for (var index = 0; index < rows.Count; index++)
            for (var column = 0; column < rows[index].Count; column++)
                if (!spans.ContainsKey((index, column)))
                {
                    var (width, narrowest) = Measure(rows[index][column]);
                    widths[column]         = Math.Max(widths[column], width);
                    least[column]          = Math.Max(least[column], narrowest);
                }

        // The last column of a merged cell gets what its text needs besides the others
        foreach (var ((index, column), span) in spans)
        {
            var (width, narrowest) =  Measure(rows[index][column]);
            var last               =  column + span - 1;
            var gaps               =  Gap * (span - 1);
            widths[last]           += Math.Max(0, width - gaps - widths.AsSpan(column, span).ToArray().Sum());
            least[last]            += Math.Max(0, Math.Min(narrowest, widths[last]) - gaps - least.AsSpan(column, span).ToArray().Sum());
        }

        var fitting = FitColumns(widths, least, Math.Max(room.Columns, LeastWidth));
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
                               ? CutCell(rows[index][column], width)
                               : new([], 0, false);

                var free = width - cell.Width;
                var before = (column < table.Aligns.Count
                                  ? table.Aligns[column]
                                  : TableAlign.Left) switch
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
                result.Add(new() { Text = More });
            }
        }

        return result;

        // How wide a cell is, and how narrow it can be cut
        static (int Width, int Least) Measure(Cell cell)
        {
            var width = (int) Math.Ceiling(cell.Width);
            return (width,
                    width is > LeastWidth and <= LongestNumber && cell.IsNumber
                        ? width
                        : Math.Min(width, LeastWidth));
        }
    }

    // The cell as shown. Other sizes would shift the columns after it, and only a whole line can be tapped, so there are neither sizes nor links.
    private static Cell ReadCell(List<FormatRun> cell, Dictionary<FormatRun, double?> results, ResolveTexts texts, LineRoom room, bool isHeader)
    {
        var runs      = new List<FormatRun>();
        var width     = 0d;
        var afterTick = false;
        foreach (var run in cell)
        {
            var shown = run with
            {
                Text = (run.Calc is not null
                            ? texts.ShowResult(run, results[run])
                            : TextFormat.ShowText(run, texts)).Replace('\t', ' '),
                Bold = run.Bold || isHeader,
                Size = null,
                Link = null,
                Calc = null,
                Fallback = null,
                Tick = null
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
            width += Measure(shown);
        }

        return new(runs,
                   width,
                   cell.Exists(run => run.Calc is not null && results[run] is not null)
                || width <= LongestNumber && TableFormat.ReadNumber(string.Concat(runs.Select(run => run.Text))) is not null);
    }

    /// <summary>
    ///     The widths of the columns that are shown.
    /// </summary>
    private static List<int> FitColumns(int[] widths, int[] least, int columns)
    {
        if (widths.Sum(width => (long) width) + Gap * (widths.Length - 1) <= columns)
            return [.. widths];

        var count = widths.Length;
        while (count > 1 && least.Take(count).Sum() > RoomFor(count))
            count--;

        // The widest columns are cut to the same width, and what is left then goes to the first of them
        var room = RoomFor(count);
        if (count == 1)
            return [Math.Min(widths[0], room)];

        var most = Math.Min(widths.Take(count).Max(), room);
        while (most > 1 && Enumerable.Range(0, count).Sum(WidthOf) > room)
            most--;

        var left = room - Enumerable.Range(0, count).Sum(WidthOf);
        return Enumerable.Range(0, count)
                         .Select(column => widths[column] > most && least[column] <= most && left-- > 0
                                               ? most + 1
                                               : WidthOf(column))
                         .ToList();

        int WidthOf(int column)
            => Math.Max(least[column], Math.Min(widths[column], most));

        int RoomFor(int count)
            => columns
             - Gap * (count - 1)
             - (count < widths.Length
                    ? MoreWidth
                    : 0);
    }

    // At most the given width, with "…" at the end when something was cut
    private static Cell CutCell(Cell cell, int most)
    {
        if (cell.Width <= most)
            return cell;

        var runs  = new List<FormatRun>();
        var width = 0d;
        foreach (var run in cell.Runs)
        {
            var whole = Measure(run);
            if (width + whole <= most - 1)
            {
                runs.Add(run);
                width += whole;
                continue;
            }

            var text     = new StringBuilder();
            var elements = StringInfo.GetTextElementEnumerator(run.Text);
            while (run.Stretch is null && elements.MoveNext())
            {
                var element      = elements.GetTextElement();
                var elementWidth = MeasureElement(element) * ScaleOf(run);
                if (width + elementWidth > most - 1)
                    break;

                text.Append(element);
                width += elementWidth;
            }

            // No space before the "…"
            while (text.Length > 0 && text[^1] == ' ')
            {
                text.Length--;
                width -= ScaleOf(run);
            }

            runs.Add(run with
            {
                Text = text + More,
                Stretch = null
            });

            return new(runs, width + ScaleOf(run), cell.IsNumber);
        }

        return new(runs, width, cell.IsNumber);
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

    // Results are numbers too: their separators depend on the language, and a cell with "1,525.0" isn't read as one
    private sealed record Cell(List<FormatRun> Runs, double Width, bool IsNumber);

    #region Measuring
    private static double Measure(FormatRun run)
    {
        if (run.Stretch is {} width)
            return width;

        // Below the combining marks every character is as wide as the others
        if (!run.Text.AsSpan().ContainsAnyExceptInRange('\0', '\u02FF'))
            return run.Text.Length * ScaleOf(run);

        var result   = 0;
        var elements = StringInfo.GetTextElementEnumerator(run.Text);
        while (elements.MoveNext())
            result += MeasureElement(elements.GetTextElement());

        return result * ScaleOf(run);
    }

    // Superscripts and subscripts are smaller
    private static double ScaleOf(FormatRun run)
        => Math.Pow(TextFormat.ScriptSize, run.Scripts.Count);

    // A character with its marks: emojis and East Asian characters take the room of two
    private static int MeasureElement(string element)
        => Rune.TryGetRuneAt(element, 0, out var rune)
               ? Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark
                     ? 0
                     : element.Contains('\uFE0F')
                    || rune.Value is >= 0x1100 and <= 0x115F
                           or >= 0x2E80 and <= 0xA4CF
                           or >= 0xAC00 and <= 0xD7A3
                           or >= 0xF900 and <= 0xFAFF
                           or >= 0xFE30 and <= 0xFE6F
                           or >= 0xFF00 and <= 0xFF60
                           or >= 0xFFE0 and <= 0xFFE6
                           or >= 0x1F300 and <= 0x1FAFF
                           or >= 0x20000 and <= 0x3FFFD
                         ? 2
                         : 1
               : 1;
    #endregion
}