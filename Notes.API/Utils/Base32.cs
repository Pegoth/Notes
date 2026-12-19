namespace Notes.API.Utils;

/// <summary>
///     Base32 of RFC 4648 without padding, the form authenticator apps take their keys in.
/// </summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        var result = new char[(bytes.Length * 8 + 4) / 5];
        var buffer = 0;
        var bits   = 0;
        var index  = 0;
        foreach (var b in bytes)
        {
            buffer =  (buffer << 8 | b) & 0xFFF;
            bits   += 8;
            while (bits >= 5)
            {
                bits            -= 5;
                result[index++] =  Alphabet[buffer >> bits & 31];
            }
        }

        // The last bits, filled up with zeros
        if (bits > 0)
            result[index] = Alphabet[buffer << 5 - bits & 31];

        return new(result);
    }
}