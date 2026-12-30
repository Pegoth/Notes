using System.Globalization;
using System.Text;

namespace Notes.Droid.Formatting;

/// <summary>
///     A cell as a widget shows it.
/// </summary>
/// <param name="Width">In characters.</param>
/// <param name="IsNumber">Results are numbers too: their separators depend on the language, and a cell with "1,525.0" isn't read as one.</param>
internal sealed record TableCell(List<FormatRun> Runs, double Width, bool IsNumber);

/// <summary>
///     How wide the texts of a table are in a font whose characters are all equally wide, and how its columns share the room of a widget.
///     When it is too wide, the widest columns get narrower first, and the last ones are left out when all are as narrow as they can be. Numbers stay whole: a part of one looks like
///     another number.
/// </summary>
internal static class TableMeasure
{
    // Columns don't get narrower than this; when that isn't enough, the last ones are left out
    public const int LeastWidth = 5;

    // Longer numbers than this are treated like texts, so one of them doesn't take the whole width
    public const int LongestNumber = 16;

    // After a text that was cut, and in place of the columns that were left out
    public const string More = "…";

    // Against the noise of adding up the widths
    private const double Noise = 1e-6;

    /// <summary>
    ///     A cell of the given runs, whose results are in <paramref name="results" />.
    /// </summary>
    public static TableCell CreateCell(List<FormatRun> source, Dictionary<FormatRun, double?> results, List<FormatRun> shown, double width)
        => new(shown,
               width,
               source.Exists(run => run.Calc is not null && results[run] is not null)
            || width <= LongestNumber && TableFormat.ReadNumber(string.Concat(shown.Select(run => run.Text))) is not null);

    #region Columns
    /// <summary>
    ///     How wide each column is, and how narrow it can get.
    /// </summary>
    /// <param name="gap">The room between two columns, which a merged cell has too.</param>
    /// <param name="leastOf">How narrow a cell can get.</param>
    public static (int[] Widths, int[] Least) MeasureColumns(List<List<TableCell>> rows, IReadOnlyList<TableMerge> merges, double gap, Func<TableCell, int> leastOf)
    {
        // How many columns the merged cells take
        var spans  = merges.Where(merge => merge.Columns > 1).ToDictionary(merge => (merge.Row, merge.Column), merge => merge.Columns);
        var widths = new int[rows.Max(row => row.Count)];
        var least  = new int[widths.Length];
        for (var index = 0; index < rows.Count; index++)
        for (var column = 0; column < rows[index].Count; column++)
            if (!spans.ContainsKey((index, column)))
            {
                var cell = rows[index][column];
                widths[column] = Math.Max(widths[column], WidthOf(cell));
                least[column]  = Math.Max(least[column], leastOf(cell));
            }

        // The last column of a merged cell gets what its text needs besides the others
        foreach (var ((index, column), span) in spans)
        {
            var cell = rows[index][column];
            var last = column + span - 1;
            var gaps = gap * (span - 1);
            widths[last] += Missing(WidthOf(cell), widths);
            least[last]  += Missing(Math.Min(leastOf(cell), widths[last]), least);

            int Missing(int width, int[] columns)
                => Math.Max(0, (int) Math.Ceiling(width - gaps - columns.AsSpan(column, span).ToArray().Sum() - Noise));
        }

        return (widths, least);
    }

    /// <summary>
    ///     How narrow a cell can get when its text is cut.
    /// </summary>
    public static int LeastOfCut(TableCell cell)
        => cell is { IsNumber: true, Width: <= LongestNumber }
               ? WidthOf(cell)
               : Math.Min(WidthOf(cell), LeastWidth);

    public static int WidthOf(TableCell cell)
        => (int) Math.Ceiling(cell.Width - Noise);

    /// <summary>
    ///     The widths of the columns that are shown: fewer than there are when they don't all fit.
    /// </summary>
    /// <param name="columns">The room of all columns with their gaps, in characters.</param>
    /// <param name="gap">The room that each column takes besides its text.</param>
    /// <param name="more">The room for the mark that columns were left out.</param>
    public static List<int> FitColumns(int[] widths, int[] least, double columns, double gap, double more)
    {
        if (widths.Sum(width => (long) width) <= RoomFor(widths.Length))
            return [.. widths];

        var count = widths.Length;
        while (count > 1 && least.Take(count).Sum() > RoomFor(count))
            count--;

        // The widest columns are cut to the same width, and what is left then goes to the first of them
        var room = RoomFor(count);
        if (count == 1)
            return [Math.Min(widths[0], room)];

        var most = Math.Min(widths.Take(count).Max(), room);
        while (most > 1 && Enumerable.Range(0, count).Sum(WidthOfColumn) > room)
            most--;

        var left = room - Enumerable.Range(0, count).Sum(WidthOfColumn);
        return Enumerable.Range(0, count)
                         .Select(column => widths[column] > most && least[column] <= most && left-- > 0
                                               ? most + 1
                                               : WidthOfColumn(column))
                         .ToList();

        int WidthOfColumn(int column)
            => Math.Max(least[column], Math.Min(widths[column], most));

        int RoomFor(int count)
            => (int) Math.Floor(columns
                              - gap * count
                              - (count < widths.Length
                                     ? more
                                     : 0)
                              + Noise);
    }
    #endregion

    #region Texts
    /// <summary>
    ///     The cell at most as wide as given, with "…" at the end when something was cut. A link's site is never cut, because the start of one can look like another site.
    /// </summary>
    /// <param name="tickWidth">How wide a tick box is, in characters.</param>
    public static TableCell CutCell(TableCell cell, double most, double tickWidth = 1)
    {
        if (cell.Width <= most + Noise)
            return cell;

        var runs  = new List<FormatRun>();
        var width = 0d;
        foreach (var run in cell.Runs)
        {
            var whole = Measure(run, tickWidth);
            if (width + whole <= most - 1)
            {
                runs.Add(run);
                width += whole;
                continue;
            }

            var text     = new StringBuilder();
            var elements = StringInfo.GetTextElementEnumerator(run.Text);
            while (run is { Stretch: null, Host: false } && elements.MoveNext())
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

            return cell with
            {
                Runs = runs,
                Width = width + ScaleOf(run)
            };
        }

        return cell with
        {
            Runs = runs,
            Width = width
        };
    }

    /// <summary>
    ///     How wide a run is, in characters.
    /// </summary>
    public static double Measure(FormatRun run, double tickWidth = 1)
    {
        if (run.Stretch is {} width)
            return width;

        if (run.Text is "☐" or "☑")
            return tickWidth * ScaleOf(run);

        return Measure(run.Text) * ScaleOf(run);
    }

    public static int Measure(string text)
    {
        // Below the combining marks every character is as wide as the others
        if (!text.AsSpan().ContainsAnyExceptInRange('\0', '\u02FF'))
            return text.Length;

        var result   = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
            result += MeasureElement(elements.GetTextElement());

        return result;
    }

    // Superscripts and subscripts are smaller
    private static double ScaleOf(FormatRun run)
        => Math.Pow(TextFormat.ScriptSize, run.Scripts.Count)
         * (run.Size is {} size
                ? TextFormat.Sizes[size]
                : 1);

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