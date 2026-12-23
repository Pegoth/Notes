using System.Text.RegularExpressions;

namespace Notes.Droid.Formatting;

/// <summary>
///     The addresses that become links, and the check that a link's text doesn't name another site than the one it opens.
///     Character classes are spelled out, because <c>\s</c>, <c>\d</c> and <c>\w</c> take any script's characters in .NET.
///     A port of the SPA's <c>Notes.Client/src/utils/linkHost.ts</c>: both are checked against <c>textFormat.cases.json</c> (<c>Notes.API.Tests</c> links this file).
/// </summary>
public static partial class LinkHost
{
    /// <summary>
    ///     The endings of file names that aren't also top level domains, so "report.pdf" names no site ("readme.md" and "backup.zip" do).
    /// </summary>
    public static readonly IReadOnlySet<string> FileTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "apk",
        "avi",
        "bat",
        "bmp",
        "cfg",
        "conf",
        "cpp",
        "cs",
        "csproj",
        "css",
        "csv",
        "dll",
        "doc",
        "docx",
        "dxf",
        "epub",
        "exe",
        "flac",
        "gif",
        "gz",
        "heic",
        "htm",
        "html",
        "ico",
        "ics",
        "ini",
        "iso",
        "jar",
        "jpeg",
        "jpg",
        "js",
        "json",
        "jsx",
        "log",
        "mjs",
        "mkv",
        "msi",
        "odp",
        "ods",
        "odt",
        "ogg",
        "pdf",
        "png",
        "ppt",
        "pptx",
        "psd",
        "rar",
        "rtf",
        "scss",
        "sln",
        "slnx",
        "sql",
        "stl",
        "svg",
        "tar",
        "tif",
        "tiff",
        "ts",
        "tsv",
        "tsx",
        "txt",
        "vue",
        "wav",
        "webm",
        "webp",
        "xaml",
        "xls",
        "xlsx",
        "xml",
        "yaml",
        "yml"
    };

    /// <summary>
    ///     The host of an address that can be a link; null for anything else.
    /// </summary>
    public static string? ReadHost(string address)
        => !HiddenPattern().IsMatch(address) && AddressPattern().Match(address) is { Success: true } match
               ? match.Groups[1].Value
               : null;

    /// <summary>
    ///     Whether the text holds something a link could be made of; false means <see cref="FindAddresses" /> finds nothing.
    /// </summary>
    public static bool MayHaveAddress(string text)
        => SchemePattern().IsMatch(text);

    /// <summary>
    ///     The addresses in plain text. The punctuation after one and a closing bracket it didn't open aren't part of it.
    /// </summary>
    public static List<(int Start, int End)> FindAddresses(string text)
    {
        var addresses = new List<(int Start, int End)>();
        foreach (Match match in PlainPattern().Matches(text))
        {
            // Part of another word ("xhttps://")
            if (match.Index > 0 && char.IsAsciiLetterOrDigit(text[match.Index - 1]))
                continue;

            var address = TrimClosing(match.Value);
            if (ReadHost(address) is not null)
                addresses.Add((match.Index, match.Index + address.Length));
        }

        return addresses;
    }

    private static string TrimClosing(string address)
    {
        // How many more closing brackets than opening ones there are: only those don't belong to the address
        var round  = address.AsSpan().Count(')') - address.AsSpan().Count('(');
        var square = address.AsSpan().Count(']') - address.AsSpan().Count('[');
        var end    = address.Length;
        for (; end > 0; end--)
        {
            var isPart = address[end - 1] switch
            {
                ')'      => round-- <= 0,
                ']'      => square-- <= 0,
                var last => !IsClosing(last)
            };

            if (isPart)
                break;
        }

        return address[..end];
    }

    // The punctuation of the sentence around an address
    private static bool IsClosing(char character)
        => ".,;:!?*'\"".Contains(character) || character is '\u00AB' or '\u00BB' or >= '\u2018' and <= '\u201F' or '\u2026';

    /// <summary>
    ///     Whether a link's text shows nothing.
    /// </summary>
    public static bool IsBlank(string text)
        => HiddenPattern().Replace(text, "").All(IsSpace);

    /// <summary>
    ///     The sites a text names, in order, each with the part of the text it takes. Words name none ("My shop"), but every address does, with or without a scheme. A host
    ///     that can't be told is empty, which fits no link.
    /// </summary>
    public static List<(int Start, int End, string Host)> FindNamedSites(string text)
    {
        // Invisible characters can't hide an address, so it is looked for without them; the places are those with them
        var hidden  = HiddenPattern().Matches(text);
        var passed  = 0;
        var removed = 0;

        return FindNamedHosts(Clean(text)).Select(named => (PlaceOf(named.Start), PlaceOf(named.End - 1) + 1, named.Host)).ToList();

        int PlaceOf(int index)
        {
            for (; passed < hidden.Count && hidden[passed].Index <= index + removed; passed++)
                removed += hidden[passed].Length;

            return index + removed;
        }
    }

    /// <summary>
    ///     Whether the text names exactly the host, so it shows where the link goes. Only the widgets ask, which have no tooltip.
    /// </summary>
    public static bool ShowsHost(string text, string host)
        => FindNamedHosts(Clean(text)).Any(named => Normalize(named.Host) == Normalize(host));

    private static string Clean(string text)
        => DotPattern().Replace(HiddenPattern().Replace(text, ""), ".");

    // The hosts a text names, with the part of the text each address takes. A host that can't be told is empty, which fits nothing.
    private static List<(int Start, int End, string Host)> FindNamedHosts(string text)
    {
        var hosts = new List<(int Start, int End, string Host)>();
        for (var match = NamedPattern().Match(text); match.Success;)
        {
            var end    = match.Index + match.Length;
            var scheme = SchemePattern().Match(match.Value);
            var host = scheme.Success
                           ? ReadAuthority(match.Value[scheme.Length..])
                           : ReadBareHost(match.Value);

            if (host is not null)
            {
                if (!scheme.Success)
                    end += PortAndPathPattern().Match(text, end).Length;

                hosts.Add((match.Index, end, host));
            }

            match = NamedPattern().Match(text, end);
        }

        return hosts;
    }

    // The host after a scheme; null when there is only the scheme, or an ellipsis after it
    private static string? ReadAuthority(string rest)
    {
        var hostEnd = HostEndPattern().Match(rest);
        var authority = hostEnd.Success
                            ? rest[..hostEnd.Index]
                            : rest;

        if (authority.Contains('@'))
            return "";

        var host = PortPattern().Replace(authority, "").TrimEnd('.');
        return host.Length == 0 && (!hostEnd.Success || hostEnd.Value == "\u2026")
                   ? null
                   : host;
    }

    // A host without a scheme: "example.com", "192.168.1.2", or the start of "example.com-on"; null for other words and for file names
    private static string? ReadBareHost(string word)
    {
        if (IpAddressPattern().IsMatch(word))
            return word;

        var labels = word.Split('.');
        for (var last = labels.Length - 1; last > 0; last--)
            if (TopLevelPattern().Match(labels[last]) is { Success: true } top)
                return last == labels.Length - 1 && FileTypes.Contains(top.Value.ToLowerInvariant())
                           ? null
                           : string.Join('.', labels[..last].Append(top.Value));

        return null;
    }

    // Compared without case and "www."
    private static string Normalize(string host)
    {
        var lower = host.ToLowerInvariant();
        return lower.StartsWith("www.", StringComparison.Ordinal) && lower.IndexOf('.', 4) != -1
                   ? lower[4..]
                   : lower;
    }

    /// <summary>
    ///     Whether a link to the host may show the other one: the same host, or a parent of it ("example.com" for "shop.example.com").
    /// </summary>
    public static bool FitsHost(string named, string host)
    {
        var name = Normalize(named);
        var own  = Normalize(host);
        return name == own || name.Contains('.') && !IpAddressPattern().IsMatch(own) && own.EndsWith($".{name}", StringComparison.Ordinal);
    }

    private static bool IsSpace(char character)
        => SpacePattern().IsMatch([character]);

    #region Patterns
    // White space and control characters
    private const string Space = @"\x00-\x20\x7F-\xA0\u1680\u2000-\u200A\u2028\u2029\u202F\u205F\u3000";

    // Characters that show nothing or turn the text's direction
    private const string Invisible = @"\u00AD\u034F\u061C\u115F\u1160\u17B4\u17B5\u180B-\u180F\u200B-\u200F\u202A-\u202E\u2060-\u206F\u3164\uFE00-\uFE0F\uFEFF\uFFA0";

    // The letters outside ASCII, more or less: no spaces, punctuation or symbols
    private const string Letter = @"\u00C0-\u167F\u1681-\u1FFF\u2C00-\u2DFF\u3005-\u3007\u3021-\u3029\u3031-\uDFFF\uF900-\uFDFF\uFE70-\uFEFC\uFF10-\uFF19\uFF21-\uFF3A\uFF41-\uFF5A\uFF66-\uFFDC";

    private const string Label  = $"[A-Za-z0-9_{Letter}-]+";
    private const string Host   = $@"{Label}(?:\.{Label})*";
    private const string Scheme = "[Hh][Tt][Tt][Pp][Ss]?://";

    // What an address runs to in a text: white space, or a character that can't be in one
    private const string Rest = $"[^{Space}<>\"{{}}\\u0060]*";

    // The whole address: http or https, a plain host (no user name, "%" or "\", which programs read differently), a port, and a path without white space
    [GeneratedRegex($@"^{Scheme}({Host})(?::[0-9]{{1,5}})?(?:[/?#][^{Space}<>""{{}}\\\u0060]*)?\z")]
    private static partial Regex AddressPattern();

    [GeneratedRegex(Scheme)]
    private static partial Regex SchemePattern();

    [GeneratedRegex(Scheme + Rest)]
    private static partial Regex PlainPattern();

    [GeneratedRegex($"[{Space}]")]
    private static partial Regex SpacePattern();

    [GeneratedRegex($@"[{Invisible}]|\uDB40[\uDC00-\uDFFF]")]
    private static partial Regex HiddenPattern();

    // What may name a site in a link's text: an address with its scheme, or a word that may be a host alone, with the port and the path after it
    [GeneratedRegex($"{Scheme}{Rest}|{Host}")]
    private static partial Regex NamedPattern();

    [GeneratedRegex($@"\G(?::[0-9]+)?[/?#]{Rest}")]
    private static partial Regex PortAndPathPattern();

    // The end of the part that holds the host
    [GeneratedRegex(@"[/?#\\',;!()\[\]|^\u00AB\u00BB\u2018-\u201F\u2026]")]
    private static partial Regex HostEndPattern();

    [GeneratedRegex(@":[0-9]*\z")]
    private static partial Regex PortPattern();

    // Characters that browsers take for the dot of a host, or that look like it
    [GeneratedRegex(@"[\u2024\u3002\uFF0E\uFF61]")]
    private static partial Regex DotPattern();

    // A top level domain at the start of a label: "com", and "com" in "com-on". An emoji after a full stop isn't one.
    [GeneratedRegex($@"^(?![\uD83C-\uD83E])(?:[Xx][Nn]--[A-Za-z0-9-]+|[A-Za-z{Letter}]{{2,}}(?=[_-]|\z))")]
    private static partial Regex TopLevelPattern();

    [GeneratedRegex(@"^[0-9]{1,3}(?:\.[0-9]{1,3}){3}\z")]
    private static partial Regex IpAddressPattern();
    #endregion
}