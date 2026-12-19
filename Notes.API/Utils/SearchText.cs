using System.Globalization;
using System.Text;

namespace Notes.API.Utils;

/// <summary>
///     Text matching that ignores case and accents, like the web app's filter (<c>noteSearch.ts</c>).
/// </summary>
public static class SearchText
{
    /// <summary>
    ///     Lower case without accents, so "Bevásárlás" is found by "bevasarlas".
    /// </summary>
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
                folded.Append(char.ToLowerInvariant(c));

        return folded.ToString();
    }

    /// <summary>
    ///     The folded words of a search.
    /// </summary>
    public static string[] GetWords(string? query)
        => Fold(query ?? "").Split((char[]?) null, StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    /// <summary>
    ///     At most <paramref name="maxLength" /> characters of a text: its start, or the part from the first line with one of the words.
    /// </summary>
    public static string GetPreview(string text, IReadOnlyCollection<string> words, int maxLength)
    {
        var start = 0;
        if (words.Count > 0)
            for (var lineStart = 0; lineStart < text.Length;)
            {
                var lineEnd = text.IndexOf('\n', lineStart);
                if (lineEnd < 0)
                    lineEnd = text.Length;

                var line  = Fold(text[lineStart..lineEnd]);
                var match = words.Select(w => line.IndexOf(w, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
                if (match >= 0)
                {
                    // Folding hardly changes the length, so the position is close enough for a preview
                    start = lineStart + Math.Clamp(match - maxLength / 4, 0, lineEnd - lineStart);
                    break;
                }

                lineStart = lineEnd + 1;
            }

        if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start]))
            start--;

        var end = Math.Min(text.Length, start + maxLength);
        if (end < text.Length && char.IsHighSurrogate(text[end - 1]))
            end--;

        return (start > 0
                    ? "…"
                    : "")
             + text[start..end]
             + (end < text.Length
                    ? "…"
                    : "");
    }
}
