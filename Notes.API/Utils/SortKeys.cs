namespace Notes.API.Utils;

/// <summary>
///     Makes sort keys for the notes and groups that AI apps add and move. A port of the web app's <c>sync/keys.ts</c> and of the fractional-indexing package under it, held to
///     the same cases (<c>keys.cases.json</c>), so both put a note in the same place.
/// </summary>
public static class SortKeys
{
    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    private const int MaxLength = 256;

    // The longest integer part with the lowest value: nothing sorts before it
    private static readonly string SmallestInteger = "A" + new string('0', 26);

    /// <summary>
    ///     Whether a key can be generated next to this one. Sync accepts any base62 key, so another client could have stored one that isn't valid.
    /// </summary>
    public static bool IsValid(string key)
    {
        if (key.Length is 0 or > MaxLength || !key.All(char.IsAsciiLetterOrDigit) || !char.IsAsciiLetter(key[0]) || key == SmallestInteger)
            return false;

        var length = GetIntegerLength(key[0]);
        return length <= key.Length && (length == key.Length || key[^1] != '0');
    }

    /// <summary>
    ///     A key between two neighbours of the list. Null stands for the start or the end.
    /// </summary>
    /// <param name="previous">The key before the new one. An invalid one counts as the start.</param>
    /// <param name="following">
    ///     The keys after the new one, in order. The first one that is valid and sorts after <paramref name="previous" /> is the upper end, because equal keys may not have been
    ///     repaired yet.
    /// </param>
    public static string GetBetween(string? previous, IEnumerable<string> following)
    {
        var lower = previous is not null && IsValid(previous)
                        ? previous
                        : null;

        var upper = following.FirstOrDefault(k => IsValid(k) && (lower is null || string.CompareOrdinal(k, lower) > 0));

        // The fallback is only needed at the very ends of the key space
        return Generate(lower, upper) ?? Generate(lower, null)!;
    }

    /// <summary>
    ///     The key that puts an item right before or right after a neighbour, like dragging it there.
    /// </summary>
    /// <param name="others">The sort keys of every other item in display order, also of those the user doesn't see there.</param>
    /// <param name="neighbour">The neighbour's index in <paramref name="others" />.</param>
    /// <param name="after">Right after the neighbour instead of right before it.</param>
    public static string GetBeside(IReadOnlyList<string> others, int neighbour, bool after)
    {
        var index = after
                        ? neighbour + 1
                        : neighbour;

        return GetBetween(index > 0
                              ? others[index - 1]
                              : null,
                          others.Skip(index));
    }

    /// <summary>
    ///     Generates the key between two valid keys in order, or null at the ends of the key space.
    /// </summary>
    private static string? Generate(string? a, string? b)
    {
        if (a is null)
        {
            if (b is null)
                return "a0";

            var first = GetIntegerPart(b);
            if (first == SmallestInteger)
                return first + GetMidpoint("", b[first.Length..]);

            return first.Length < b.Length
                       ? first
                       : Decrement(first);
        }

        var integer  = GetIntegerPart(a);
        var fraction = a[integer.Length..];
        if (b is null)
            return Increment(integer) ?? integer + GetMidpoint(fraction, null);

        var upper = GetIntegerPart(b);
        if (integer == upper)
            return integer + GetMidpoint(fraction, b[upper.Length..]);

        var next = Increment(integer);
        if (next is null)
            return null;

        return string.CompareOrdinal(next, b) < 0
                   ? next
                   : integer + GetMidpoint(fraction, null);
    }

    /// <summary>
    ///     The digits halfway between two fractions. Null is the end, and neither ends with a zero.
    /// </summary>
    private static string GetMidpoint(string a, string? b)
    {
        if (b is not null)
        {
            // The common start stays, with a padded with zeros
            var common = 0;
            while (common < b.Length
                && (common < a.Length
                        ? a[common]
                        : '0')
                == b[common])
                common++;

            if (common > 0)
                return b[..common] + GetMidpoint(a[Math.Min(common, a.Length)..], b[common..]);
        }

        var low = a.Length > 0
                      ? Digits.IndexOf(a[0])
                      : 0;

        var high = b is null
                       ? Digits.Length
                       : Digits.IndexOf(b[0]);

        if (high - low > 1)
            return Digits[(low + high + 1) / 2].ToString();

        // The first digits follow each other
        if (b is { Length: > 1 })
            return b[..1];

        return Digits[low]
             + GetMidpoint(a.Length > 0
                               ? a[1..]
                               : "",
                           null);
    }

    /// <summary>
    ///     The length of the integer part, which its first letter tells: a is 2 and z 27, Z is 2 and A 27.
    /// </summary>
    private static int GetIntegerLength(char head)
        => head >= 'a'
               ? head - 'a' + 2
               : 'Z' - head + 2;

    private static string GetIntegerPart(string key)
        => key[..GetIntegerLength(key[0])];

    private static string? Increment(string integer)
    {
        var digits = integer[1..].ToCharArray();
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = Digits.IndexOf(digits[i]) + 1;
            if (digit < Digits.Length)
            {
                digits[i] = Digits[digit];
                return integer[0] + new string(digits);
            }

            digits[i] = '0';
        }

        // Every digit overflowed: the next letter, with as many digits as it stands for
        return integer[0] switch
        {
            'z' => null,
            'Z' => "a0",
            _   => GetFilled((char) (integer[0] + 1), '0')
        };
    }

    private static string? Decrement(string integer)
    {
        var digits = integer[1..].ToCharArray();
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var digit = Digits.IndexOf(digits[i]) - 1;
            if (digit >= 0)
            {
                digits[i] = Digits[digit];
                return integer[0] + new string(digits);
            }

            digits[i] = 'z';
        }

        return integer[0] switch
        {
            'A' => null,
            'a' => "Zz",
            _   => GetFilled((char) (integer[0] - 1), 'z')
        };
    }

    private static string GetFilled(char head, char digit)
        => head + new string(digit, GetIntegerLength(head) - 1);
}
