using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Notes.Droid.Formatting;

/// <summary>
///     Raised (superscript) or lowered (subscript) text.
/// </summary>
public enum FormatScript
{
    Power,
    Subscript
}

/// <summary>
///     Code inside a line, or a block of lines of its own.
/// </summary>
public enum FormatCode
{
    None,
    Inline,
    Block
}

/// <summary>
///     A slider's definition. The app draws a slider on a line of its own; the widgets leave it out and calculate with its default value.
/// </summary>
/// <param name="Name">The variable's name, in lower case.</param>
/// <param name="Value">The default value.</param>
public sealed record SliderDefinition(string Name, double Min, double Value, double Max, double Step);

/// <summary>
///     A piece of text with one look. <see cref="Size" /> is null for the normal size.
///     A separator line is a run of its own, with its hyphens as the text and no look.
///     A code block's text is its lines, without the line breaks after its opening tag and before its closing one.
///     A slider is a run of its own, with its label as the text and no look. A calculation is a run of its own with empty text, in the look around it.
/// </summary>
public sealed record FormatRun
{
    public required string Text { get; init; }

    public bool Separator { get; init; }

    public bool Bold { get; init; }

    public bool Italic { get; init; }

    public bool Underline { get; init; }

    // A key of TextFormat.Colors
    public string? Color { get; init; }

    // An index into TextFormat.Sizes
    public int? Size { get; init; }

    // Superscripts and subscripts, outermost first
    public IReadOnlyList<FormatScript> Scripts { get; init; } = [];

    public FormatCode Code { get; init; }

    public SliderDefinition? Slider { get; init; }

    // A calculation's expression, as typed without the spaces around it
    public string? Calc { get; init; }

    // The text a calculation shows when it fails, when its tag was closed
    public string? Fallback { get; init; }

    // The address the text opens
    public string? Link { get; init; }

    // The link's text named another site than its address: a run of its own with empty text and no look, for a message
    public bool Mismatch { get; init; }

    // The site a link opens, which AddHosts puts after its text
    public bool Host { get; init; }

    // Separators, code blocks, sliders, calculations and mismatched links never join their neighbours
    public bool HasSameStyle(FormatRun other)
        => !Separator
        && !other.Separator
        && !Mismatch
        && !other.Mismatch
        && Host == other.Host
        && Link == other.Link
        && Slider is null
        && other.Slider is null
        && Calc is null
        && other.Calc is null
        && Code != FormatCode.Block
        && Code == other.Code
        && Bold == other.Bold
        && Italic == other.Italic
        && Underline == other.Underline
        && Color == other.Color
        && Size == other.Size
        && Scripts.SequenceEqual(other.Scripts);
}

/// <summary>
///     Text formatting: <c>${name}</c> or <c>${name:value}</c> (also <c>${name=value}</c>) opens a format and <c>${/name}</c> closes it.
///     A closing tag closes the latest open tag of the same command; tags that don't pair up stay as text.
///     A line of three or more hyphens and nothing else is a separator.
///     Code is raw: <c>${code}</c> pairs with the next <c>${/code}</c>, and the tags and separators between them are text. With both tags alone on their lines it is a block.
///     A slider (<c>${slider:name/min/default/max[/step]}</c>) and a calculation (<c>${calc:expression}</c>) need no closing tag. A closing tag on the same line, with no other tag of
///     the command before it, ends the slider's label or the text shown when the calculation fails; the tags between are text, as in code.
///     A link (<c>${link:address}</c>) shows its text and opens its address. Its text may be formatted, but holds no slider, calculation, code block or other link. A plain
///     address is a link too, except in code and in a link's text. A link whose text names another site than its address (<see cref="LinkHost" />) loses its text.
///     A port of the SPA's <c>Notes.Client/src/utils/textFormat.ts</c>: both are checked against <c>textFormat.cases.json</c> (<c>Notes.API.Tests</c> links this file).
/// </summary>
public static partial class TextFormat
{
    /// <summary>
    ///     Superscripts and subscripts are drawn this much smaller than the text around them.
    /// </summary>
    public const float ScriptSize = 0.75f;

    private static readonly Dictionary<string, Command> Commands = new(StringComparer.Ordinal)
    {
        ["c"]         = Command.Color,
        ["color"]     = Command.Color,
        ["b"]         = Command.Bold,
        ["bold"]      = Command.Bold,
        ["i"]         = Command.Italic,
        ["italic"]    = Command.Italic,
        ["u"]         = Command.Underline,
        ["underline"] = Command.Underline,
        ["s"]         = Command.Size,
        ["size"]      = Command.Size,
        ["pow"]       = Command.Power,
        ["power"]     = Command.Power,
        ["sub"]       = Command.Subscript,
        ["subscript"] = Command.Subscript,
        ["code"]      = Command.Code,
        ["l"]         = Command.Link,
        ["link"]      = Command.Link,
        ["slider"]    = Command.Slider,
        ["calc"]      = Command.Calc,
        ["calculate"] = Command.Calc
    };

    // A slider's numbers stay below this, so their decimals are exact
    private const double MaxSliderNumber = 1e15;

    /// <summary>
    ///     The colours by name: readable on the light theme's white and on the dark theme's #212121.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string Light, string Dark)> Colors = new Dictionary<string, (string, string)>
    {
        ["red"]    = ("#D32F2F", "#E57373"),
        ["orange"] = ("#E65100", "#FF9800"),
        ["yellow"] = ("#8D6E00", "#FDD835"),
        ["green"]  = ("#2E7D32", "#66BB6A"),
        ["teal"]   = ("#00796B", "#26A69A"),
        ["blue"]   = ("#1976D2", "#42A5F5"),
        ["purple"] = ("#9C27B0", "#BA68C8"),
        ["pink"]   = ("#D81B60", "#F06292"),
        ["brown"]  = ("#795548", "#A1887F"),
        ["grey"]   = ("#757575", "#9E9E9E")
    };

    /// <summary>
    ///     The size levels as a factor of the text size; level 1 is the normal size.
    /// </summary>
    public static readonly IReadOnlyList<float> Sizes = [0.8f, 1f, 1.25f, 1.5f, 2f];

    /// <summary>
    ///     Whether the line, as typed, is a separator: three or more hyphens and nothing else.
    /// </summary>
    public static bool IsSeparator(string line)
        => line.Length >= 3 && !line.AsSpan().ContainsAnyExcept('-');

    /// <summary>
    ///     The text as runs of one look each, without the tags that pair up, and with each separator line, slider and calculation as a run of its own.
    ///     Text without tags and separators is one run; empty text has none.
    /// </summary>
    public static List<FormatRun> Parse(string text)
    {
        var pairs = FindPairs(text);
        var codes = pairs.Where(pair => pair.Command == Command.Code).ToList();

        // Hyphens inside code are text
        var separators = FindSeparators(text).Where(line => !codes.Any(code => code.OpenEnd <= line.Start && line.End <= code.CloseStart)).ToList();
        if (pairs.Count == 0 && separators.Count == 0 && !LinkHost.MayHaveAddress(text))
            return text.Length == 0
                       ? []
                       : [new() { Text = text }];

        // A code block's tags take the line breaks inside the block with them; a slider or a calculation is one stretch
        var tags = pairs.SelectMany(pair =>
                         {
                             if (pair.IsValue)
                                 return new[] { (Start: pair.OpenStart, End: pair.CloseEnd, Pair: pair, Kind: SweepKind.Value) };

                             var lineBreak = pair.Block
                                                 ? 1
                                                 : 0;

                             return new[] { (Start: pair.OpenStart, End: pair.OpenEnd + lineBreak, Pair: pair, Kind: SweepKind.Opening), (Start: pair.CloseStart - lineBreak, End: pair.CloseEnd, Pair: pair, Kind: SweepKind.Closing) };
                         })
                        .OrderBy(tag => tag.Start)
                        .ToList();

        var runs   = new List<FormatRun>();
        var active = new List<Pair>();

        // The link pair of each run, or an object of its own for a plain address: runs of two links never join
        var links = new List<object?>();

        void AddRun(FormatRun run, object? link)
        {
            if (run.Text.Length == 0 && run.Calc is null && run.Slider is null)
                return;

            if (runs.Count > 0 && links[^1] == link && runs[^1].HasSameStyle(run))
            {
                runs[^1] = runs[^1] with { Text = runs[^1].Text + run.Text };
                return;
            }

            runs.Add(run);
            links.Add(link);
        }

        // Plain addresses are links of their own, except in code and in a link's text
        void AddText(int start, int end)
        {
            if (start == end)
                return;

            var part = StyleOf(active, text[start..end]);
            var link = active.FindLast(pair => pair.Command == Command.Link);
            if (link is null && part.Code == FormatCode.None)
            {
                var position = 0;
                foreach (var (addressStart, addressEnd) in LinkHost.FindAddresses(part.Text))
                {
                    var address = part.Text[addressStart..addressEnd];
                    AddRun(part with { Text = part.Text[position..addressStart] }, null);
                    AddRun(part with
                           {
                               Text = address,
                               Link = address
                           },
                           new());

                    position = addressEnd;
                }

                part = part with { Text = part.Text[position..] };
            }

            AddRun(part, link);
        }

        // The text from start to end, which holds no paired tag. A separator line holds no tag at all, so each one is inside one such stretch.
        var nextSeparator = 0;

        void Add(int start, int end)
        {
            for (; nextSeparator < separators.Count && separators[nextSeparator].Start < end; nextSeparator++)
            {
                var (separatorStart, separatorEnd) = separators[nextSeparator];
                AddText(start, separatorStart);
                AddRun(new()
                       {
                           Text      = text[separatorStart..separatorEnd],
                           Separator = true
                       },
                       null);

                start = separatorEnd;
            }

            AddText(start, end);
        }

        // The text between a value pair's tags is a slider's label, or what a calculation shows when it fails
        void AddValue(Pair pair)
        {
            var inner = text[pair.OpenEnd..pair.CloseStart];
            AddRun(pair.Slider is {} slider
                       ? new()
                       {
                           Text   = inner,
                           Slider = slider
                       }
                       : StyleOf(active, "") with
                       {
                           Calc = pair.Calc,
                           Fallback = pair.CloseEnd > pair.OpenEnd
                                          ? inner
                                          : null
                       },
                   null);
        }

        var position = 0;
        foreach (var (start, end, pair, kind) in tags)
        {
            Add(position, start);
            switch (kind)
            {
                case SweepKind.Opening:
                    active.Add(pair);
                    break;
                case SweepKind.Closing:
                    active.RemoveAt(active.LastIndexOf(pair));
                    break;
                case SweepKind.Value:
                    AddValue(pair);
                    break;
            }

            position = end;
        }

        Add(position, text.Length);
        return pairs.Exists(pair => pair.Command == Command.Link)
                   ? HideMismatches(runs, links)
                   : runs;
    }

    // The runs, with one empty run in place of a link whose text names another site than its address. A plain address always names its own.
    private static List<FormatRun> HideMismatches(List<FormatRun> runs, List<object?> links)
    {
        // What the runs show together: a link's text may be only a part of an address. A calculation counts as a digit, whatever it shows.
        var texts = runs.Select(run => run.Separator || run.Slider is not null
                                           ? "\n"
                                           : run.Calc is not null
                                               ? "0"
                                               : run.Text)
                        .ToList();

        var sites    = LinkHost.FindNamedSites(string.Concat(texts));
        var result   = new List<FormatRun>();
        var position = 0;
        var site     = 0;
        for (var index = 0; index < runs.Count;)
        {
            var run  = runs[index];
            var link = links[index] as Pair;

            // The link's last run. A separator inside a link's text has no link of its own.
            var last = index;
            for (var other = index + 1; link is not null && other < runs.Count && (links[other] == link || runs[other].Separator); other++)
                if (links[other] == link)
                    last = other;

            var start = position;
            position += texts[index..(last + 1)].Sum(text => text.Length);

            // Every site the link touches must fit it, also one that only runs into it from the text around it. Those that end before it can't touch a later link either.
            while (site < sites.Count && sites[site].End <= start)
                site++;

            var mismatch = false;
            for (var other = site; link is not null && !mismatch && other < sites.Count && sites[other].Start < position; other++)
                mismatch = !LinkHost.FitsHost(sites[other].Host, LinkHost.ReadHost(run.Link!)!);

            if (mismatch)
                result.Add(new()
                {
                    Text     = "",
                    Link     = run.Link,
                    Mismatch = true
                });
            else
                result.AddRange(runs[index..(last + 1)]);

            index = last + 1;
        }

        return result;
    }

    /// <summary>
    ///     The text as shown, without the tags that pair up.
    /// </summary>
    public static string Strip(string text)
        => string.Concat(Parse(text).Select(run => run.Text));

    /// <summary>
    ///     The runs as the widgets show them. A slider is left out, with its line break when it is alone on its line, and a calculation becomes its result with the
    ///     given values (the sliders' defaults), its fallback, or <paramref name="errorText" />. A link whose text names another site becomes <paramref name="linkErrorText" />
    ///     and opens nothing.
    /// </summary>
    /// <param name="values">The values of the note's variables by name, in lower case.</param>
    public static List<FormatRun> Resolve(IEnumerable<FormatRun> runs, IReadOnlyDictionary<string, double> values, string decimalSeparator, string errorText, string linkErrorText)
    {
        var resolved = new List<FormatRun>();

        // A slider alone on its line takes the line break after it
        var dropLineBreak = false;
        foreach (var run in runs)
        {
            if (run.Slider is not null)
            {
                dropLineBreak = resolved.Count == 0 || resolved[^1].Text.EndsWith('\n');
                continue;
            }

            var text = run.Calc is {} expression
                           ? Calc.Calculate(expression, values) is {} value
                                 ? Calc.FormatNumber(value, decimalSeparator)
                                 : run.Fallback ?? errorText
                           : run.Mismatch
                               ? linkErrorText
                               : run.Text;

            if (dropLineBreak && run.Code != FormatCode.Block && text.StartsWith('\n'))
                text = text[1..];

            dropLineBreak = false;
            if (text.Length > 0 || run.Code == FormatCode.Block)
                resolved.Add(run with
                {
                    Text = text,
                    Calc = null,
                    Fallback = null,
                    Link = run.Mismatch
                               ? null
                               : run.Link
                });
        }

        // A slider alone on the last line takes the line break before it
        if (dropLineBreak && resolved.Count > 0 && resolved[^1] is { Separator: false } last && last.Text.EndsWith('\n'))
        {
            if (last.Text.Length == 1 && last.Code != FormatCode.Block)
                resolved.RemoveAt(resolved.Count - 1);
            else
                resolved[^1] = last with { Text = last.Text[..^1] };
        }

        return resolved;
    }

    /// <summary>
    ///     The runs with the site of each link after its text, in brackets, unless the text shows it: the widgets have no tooltip. A link that runs over several lines gets it on
    ///     each, because a tap on any of them opens it. Line breaks and blank parts are left without the link, so a link's runs that follow each other are on one line.
    /// </summary>
    public static List<FormatRun> AddHosts(IEnumerable<FormatRun> runs)
    {
        var result = new List<FormatRun>();

        // The link of the last runs, and what it shows on this line
        string? link  = null;
        var     shown = "";

        void EndLink()
        {
            if (link is not null && LinkHost.ReadHost(link) is {} host && !LinkHost.ShowsHost(shown, host))
                result.Add(new()
                {
                    Text = shown.EndsWith(' ')
                               ? $"({host})"
                               : $" ({host})",
                    Link = link,
                    Host = true
                });

            link  = null;
            shown = "";
        }

        foreach (var run in runs)
        {
            if (run.Link != link)
                EndLink();

            if (run.Link is null)
            {
                result.Add(run);
                continue;
            }

            var lines = run.Text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    EndLink();
                    result.Add(run with
                    {
                        Text = "\n",
                        Link = null
                    });
                }

                // A blank part inside the link belongs to it, but doesn't start it
                if (lines[i].Length == 0)
                    continue;

                if (link is null && LinkHost.IsBlank(lines[i]))
                {
                    result.Add(run with
                    {
                        Text = lines[i],
                        Link = null
                    });

                    continue;
                }

                link  =  run.Link;
                shown += lines[i];
                result.Add(run with { Text = lines[i] });
            }
        }

        EndLink();
        return result;
    }

    /// <summary>
    ///     Whether the text is a slider and nothing else: a checklist entry like that is left out of the widgets.
    /// </summary>
    public static bool IsSliderOnly(string text)
        => text.StartsWith("${slider", StringComparison.OrdinalIgnoreCase) && Parse(text) is [{ Slider: not null }];

    /// <summary>
    ///     The sliders of a note's texts by name: the first slider of a name defines it. Sliders inside code are text.
    /// </summary>
    public static Dictionary<string, SliderDefinition> FindSliders(IEnumerable<string> texts)
    {
        var sliders = new Dictionary<string, SliderDefinition>(StringComparer.Ordinal);
        foreach (var text in texts)
        {
            if (!text.Contains("${slider", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var pair in FindPairs(text))
                if (pair.Slider is {} slider)
                    sliders.TryAdd(slider.Name, slider);
        }

        return sliders;
    }

    /// <summary>
    ///     The runs line by line: a run that holds a line break is cut there.
    ///     An empty line has no runs, except in a code block, where it has an empty one, so it is still known as code. A code block's lines are always whole lines.
    /// </summary>
    public static List<List<FormatRun>> SplitLines(IEnumerable<FormatRun> runs)
    {
        var lines = new List<List<FormatRun>> { new() };
        foreach (var run in runs)
        {
            var parts = run.Text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                    lines.Add([]);

                if (parts[i].Length > 0 || run.Code == FormatCode.Block || run.Slider is not null || run.Calc is not null)
                    lines[^1].Add(run with { Text = parts[i] });
            }
        }

        return lines;
    }

    // The look of text inside the given pairs, in the order they were opened: a later colour or size wins
    private static FormatRun StyleOf(List<Pair> active, string text)
    {
        bool    bold    = false, italic = false, underline = false;
        string? color   = null;
        int?    size    = null;
        string? link    = null;
        var     code    = FormatCode.None;
        var     scripts = new List<FormatScript>();
        foreach (var pair in active)
            switch (pair.Command)
            {
                case Command.Bold:
                    bold = true;
                    break;
                case Command.Italic:
                    italic = true;
                    break;
                case Command.Underline:
                    underline = true;
                    break;
                case Command.Color:
                    color = pair.Value;
                    break;
                case Command.Size:
                    size = pair.Value![0] - '0';
                    break;
                case Command.Link:
                    link = pair.Value;
                    break;
                case Command.Power:
                    scripts.Add(FormatScript.Power);
                    break;
                case Command.Subscript:
                    scripts.Add(FormatScript.Subscript);
                    break;
                case Command.Code:
                    code = pair.Block
                               ? FormatCode.Block
                               : FormatCode.Inline;

                    break;
            }

        return new()
        {
            Text      = text,
            Bold      = bold,
            Italic    = italic,
            Underline = underline,
            Color     = color,
            Size      = size,
            Scripts   = scripts,
            Code      = code,
            Link      = link
        };
    }

    // Where the separator lines are, without their line breaks
    private static List<(int Start, int End)> FindSeparators(string text)
    {
        var separators = new List<(int Start, int End)>();
        if (!text.Contains("---", StringComparison.Ordinal))
            return separators;

        // Only '\n' ends a line, as in the SPA
        for (var start = 0; start <= text.Length;)
        {
            var end = text.IndexOf('\n', start);
            if (end == -1)
                end = text.Length;

            if (IsSeparator(text[start..end]))
                separators.Add((start, end));

            start = end + 1;
        }

        return separators;
    }

    // Whether a code pair's tags are alone on their lines: the opening tag followed and the closing tag preceded by line breaks of their own
    private static bool IsCodeBlock(string text, Tag open, Tag close)
        => (open.Start == 0 || text[open.Start - 1] == '\n')
        && open.End < text.Length
        && text[open.End] == '\n'
        && close.Start >= open.End + 2
        && text[close.Start - 1] == '\n'
        && (close.End == text.Length || text[close.End] == '\n');

    // For each tag the next one that could close it with only text between them: a code tag's next closing tag, and otherwise the next tag of the command (-1: none).
    // It is one pass, because a search from every tag would take seconds in a text with thousands of unclosed ones.
    private static int[] FindNextTags(List<Tag> tags)
    {
        var next   = new int[tags.Count];
        var latest = new Dictionary<Command, int>();
        for (var index = tags.Count - 1; index >= 0; index--)
        {
            var tag = tags[index];
            next[index] = latest.GetValueOrDefault(tag.Command, -1);
            if (tag.Command != Command.Code || tag.Closing)
                latest[tag.Command] = index;
        }

        return next;
    }

    // The tags that pair up, ordered by their opening tags. A code pair's text is raw, so the tags inside it pair with nothing.
    private static List<Pair> FindPairs(string text)
    {
        var pairs = new List<Pair>();
        if (!text.Contains("${", StringComparison.Ordinal))
            return pairs;

        var open     = new Dictionary<Command, Stack<Tag>>();
        var tags     = ReadTags(text).ToList();
        var nextTags = FindNextTags(tags);
        for (var index = 0; index < tags.Count; index++)
        {
            var tag = tags[index];
            if (tag.Command == Command.Code)
            {
                // An opening code tag pairs with the next closing one and skips the tags between; without one it stays as text
                var end = tag.Closing
                              ? -1
                              : nextTags[index];

                if (end != -1)
                {
                    var close = tags[end];
                    pairs.Add(new(Command.Code,
                                  null,
                                  tag.Start,
                                  tag.End,
                                  close.Start,
                                  close.End,
                                  IsCodeBlock(text, tag, close)));

                    index = end;
                }

                continue;
            }

            if (tag.Command is Command.Slider or Command.Calc)
            {
                // A closing tag without its opening one stays as text
                if (tag.Closing)
                    continue;

                // The next tag of the command ends it when that is a closing tag on the same line; the tags between are text
                var next   = nextTags[index];
                var closed = next != -1 && tags[next].Closing && text.IndexOf('\n', tag.End, tags[next].Start - tag.End) == -1;
                pairs.Add(new(tag.Command,
                              null,
                              tag.Start,
                              tag.End,
                              closed
                                  ? tags[next].Start
                                  : tag.End,
                              closed
                                  ? tags[next].End
                                  : tag.End,
                              false,
                              tag.Slider,
                              tag.Calc));

                if (closed)
                    index = next;

                continue;
            }

            if (!open.TryGetValue(tag.Command, out var stack))
                open[tag.Command] = stack = new();

            if (!tag.Closing)
                stack.Push(tag);
            else if (stack.TryPop(out var opener))
                pairs.Add(new(tag.Command,
                              opener.Value,
                              opener.Start,
                              opener.End,
                              tag.Start,
                              tag.End,
                              false));
        }

        return DropInvalidLinks(text, pairs.OrderBy(pair => pair.OpenStart).ToList());
    }

    // Without the link pairs that show nothing, or that hold a slider, a calculation, a code block or another link: their tags stay as text
    private static List<Pair> DropInvalidLinks(string text, List<Pair> pairs)
    {
        var dropped = new HashSet<Pair>();
        var tags = pairs.SelectMany(pair => new[] { (Pair: pair, Opens: true, Start: pair.OpenStart, End: pair.OpenEnd), (Pair: pair, Opens: false, Start: pair.CloseStart, End: pair.CloseEnd) })
                        .OrderBy(tag => tag.Start)
                        .ToList();

        // Backwards, so the links inside a link are checked before it
        for (var index = tags.Count - 1; index >= 0; index--)
        {
            var (pair, opens, _, _) = tags[index];
            if (pair.Command != Command.Link || !opens)
                continue;

            // The tags inside don't show. Formats closed inside the link may have been opened before it.
            var position = pair.OpenEnd;
            var shown    = new StringBuilder();
            for (var next = index + 1; tags[next].Start < pair.CloseStart; next++)
            {
                var (other, otherOpens, start, end) = tags[next];
                if (dropped.Contains(other))
                    continue;

                if (otherOpens && (other.IsValue || other.Command == Command.Link || other.Block))
                {
                    dropped.Add(pair);
                    break;
                }

                shown.Append(text, position, start - position);
                position = end;
            }

            if (!dropped.Contains(pair) && LinkHost.IsBlank(shown.Append(text, position, pair.CloseStart - position).ToString()))
                dropped.Add(pair);
        }

        return dropped.Count == 0
                   ? pairs
                   : pairs.Where(pair => !dropped.Contains(pair)).ToList();
    }

    private static IEnumerable<Tag> ReadTags(string text)
    {
        foreach (Match match in TagPattern().Matches(text))
        {
            if (!Commands.TryGetValue(match.Groups[2].Value.ToLowerInvariant(), out var command))
                continue;

            var               closing  = match.Groups[1].Value == "/";
            var               hasValue = match.Groups[3].Success;
            string?           value    = null;
            SliderDefinition? slider   = null;
            string?           calc     = null;
            if (closing || command is not (Command.Color or Command.Size or Command.Link or Command.Slider or Command.Calc))
            {
                // Closing tags and the other commands take no value
                if (hasValue)
                    continue;
            }
            else if (command == Command.Slider)
            {
                slider = hasValue
                             ? ReadSlider(match.Groups[3].Value)
                             : null;

                if (slider is null)
                    continue;
            }
            else if (command == Command.Calc)
            {
                // Whether the expression can be calculated shows only when it is
                calc = hasValue
                           ? TrimSpaces(match.Groups[3].Value)
                           : null;

                if (string.IsNullOrEmpty(calc))
                    continue;
            }
            else
            {
                value = hasValue
                            ? ReadValue(command, match.Groups[3].Value)
                            : null;

                if (value is null)
                    continue;
            }

            yield return new(match.Index,
                             match.Index + match.Length,
                             command,
                             closing,
                             value,
                             slider,
                             calc);
        }
    }

    // Spaces, tabs and no-break spaces around a value; spelled out, because trimming differs between JavaScript and .NET
    private static string TrimSpaces(string value)
        => value.Trim(' ', '\t', '\u00A0');

    // A slider's definition, "name/min/default/max[/step]"; null when it isn't valid
    private static SliderDefinition? ReadSlider(string value)
    {
        var parts = value.Split('/').Select(TrimSpaces).ToList();
        if (parts.Count is < 4 or > 5 || !SliderNamePattern().IsMatch(parts[0]) || !parts.Skip(1).All(part => SliderNumberPattern().IsMatch(part)))
            return null;

        // Adding zero turns -0 into 0
        var numbers = parts.Skip(1).Select(part => double.Parse(part, CultureInfo.InvariantCulture) + 0.0).ToList();
        var (min, initial, max, step) = (numbers[0], numbers[1], numbers[2], numbers.Count > 3
                                                                                 ? numbers[3]
                                                                                 : 1);

        if (numbers.Any(number => Math.Abs(number) >= MaxSliderNumber) || min >= max || initial < min || initial > max || step <= 0)
            return null;

        return new(parts[0].ToLowerInvariant(), min, initial, max, step);
    }

    // The value an opening tag of the command needs, a name in lower case; null when it isn't valid
    private static string? ReadValue(Command command, string value)
    {
        if (command == Command.Link)
        {
            var address = TrimSpaces(value);
            return LinkHost.ReadHost(address) is null
                       ? null
                       : address;
        }

        if (command == Command.Color)
        {
            var lower = value.ToLowerInvariant();
            return Colors.ContainsKey(lower)
                       ? lower
                       : null;
        }

        // One of the Sizes levels
        return SizeValuePattern().IsMatch(value)
                   ? value
                   : null;
    }

    // Anything shaped like a tag on one line; ReadTags drops the ones that aren't valid. Names are ASCII letters only, as in the SPA.
    [GeneratedRegex(@"\$\{(/?)([A-Za-z]+)(?:[:=]([^{}\n]*))?\}")]
    private static partial Regex TagPattern();

    [GeneratedRegex("^[0-4]$")]
    private static partial Regex SizeValuePattern();

    // A slider's name, and its numbers: a decimal point, no exponent. Spelled out, because \d and \w take any script's digits and letters in .NET.
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*$")]
    private static partial Regex SliderNamePattern();

    [GeneratedRegex(@"^-?(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+)$")]
    private static partial Regex SliderNumberPattern();

    private enum Command
    {
        Color,
        Bold,
        Italic,
        Underline,
        Size,
        Power,
        Subscript,
        Code,
        Link,
        Slider,
        Calc
    }

    // What Parse's sweep does at a place: opens or closes a pair, or puts a slider or a calculation
    private enum SweepKind
    {
        Opening,
        Closing,
        Value
    }

    private readonly record struct Tag
    (
        int               Start,
        int               End,
        Command           Command,
        bool              Closing,
        string?           Value,
        SliderDefinition? Slider = null,
        string?           Calc   = null
    );

    // A class, not a record: Parse finds the pair it closes by reference. A slider or a calculation without a closing tag has an empty close right after its opening tag.
    private sealed class Pair
    (
        Command           command,
        string?           value,
        int               openStart,
        int               openEnd,
        int               closeStart,
        int               closeEnd,
        bool              block,
        SliderDefinition? slider = null,
        string?           calc   = null
    )
    {
        public SliderDefinition? Slider { get; } = slider;

        public string? Calc { get; } = calc;

        // A slider or a calculation: its tags and the text between them are one run
        public bool IsValue => Command is Command.Slider or Command.Calc;

        public Command Command { get; } = command;

        public string? Value { get; } = value;

        public int OpenStart { get; } = openStart;

        public int OpenEnd { get; } = openEnd;

        public int CloseStart { get; } = closeStart;

        public int CloseEnd { get; } = closeEnd;

        // A code pair whose tags are alone on their lines
        public bool Block { get; } = block;
    }
}