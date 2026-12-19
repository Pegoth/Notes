using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace Notes.API.Utils;

/// <summary>
///     Time-based one-time passwords (RFC 6238) with the values every authenticator app supports: SHA-1, 6 digits, 30 seconds.
/// </summary>
public static class Totp
{
    public const int SecretBytes = 20;
    public const int Digits      = 6;

    private const int StepSeconds = 30;

    // Codes of this many steps before and after the current one are accepted, for clocks that are a little off
    private const int AllowedDrift = 1;

    public static long GetStep(DateTimeOffset time)
        => time.ToUnixTimeSeconds() / StepSeconds;

    public static string GetCode(ReadOnlySpan<byte> secret, long step)
    {
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(secret, counter, hash);

        // Dynamic truncation (RFC 4226, 5.3)
        var offset = hash[^1] & 0xF;
        var value  = BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & 0x7FFFFFFF;
        return (value % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The step whose code this is, or null when the code is wrong at <paramref name="time" />.
    /// </summary>
    public static long? FindStep(ReadOnlySpan<byte> secret, string code, DateTimeOffset time)
    {
        var current = GetStep(time);
        for (var step = current - AllowedDrift; step <= current + AllowedDrift; step++)
            if (GetCode(secret, step) == code)
                return step;

        return null;
    }

    /// <summary>
    ///     The address an authenticator app reads from the QR code.
    /// </summary>
    public static string GetUri(string issuer, string account, string key)
        => $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={key}&issuer={Uri.EscapeDataString(issuer)}";
}