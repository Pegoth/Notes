using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Notes.API.Interfaces;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Constants;

namespace Notes.API.Services;

/// <summary>
///     Remembers with a cookie that a user has logged in on a device. Failed logins from the user's own devices are counted apart from everyone else's, so a stranger who
///     guesses passwords can't lock the user out, and only a login on a device without the cookie leaves a notice. It gives nothing else, so it stays after a logout.
///     It is the time of the first login on the device with an HMAC, so it can't be made up, and tells who may answer which notice (<see cref="NoticeService" />).
///     All of the user's devices share one count of failed logins, so that collecting cookies gives no more guesses.
/// </summary>
public class KnownDeviceService(ISessionService sessions)
{
    private const int KeyBytes = 32;

    /// <summary>
    ///     How long a device stays known after its last login or renewal.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);

    private byte[]? _key;

    /// <summary>
    ///     Reads the key that signs the cookies, creating it on the first start.
    /// </summary>
    public async Task LoadAsync(NotesDbContext db, CancellationToken cancellationToken = default)
    {
        _key = await db.GetOrCreateKey(StateKeys.KnownDeviceKey, () => RandomNumberGenerator.GetBytes(KeyBytes), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    ///     When the user first logged in on the device, or null when they haven't, as far as its cookie tells.
    /// </summary>
    public DateTime? GetKnownSince(HttpRequest request, uint userId)
    {
        if (request.Cookies[GetCookieName(userId)] is not {} value)
            return null;

        // Version 1.14.1 set cookies without a time, and there were no notices then
        if (IsSame(value, Sign($"known-device:{userId}")))
            return DateTime.MinValue;

        var time = value.Split('.')[0];
        return IsSame(value, GetValue(userId, time)) && long.TryParse(time, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                   ? new DateTime(ticks, DateTimeKind.Utc)
                   : null;
    }

    /// <summary>
    ///     Makes the device a known one, for a year from now.
    /// </summary>
    /// <param name="response">Gets the cookie.</param>
    /// <param name="userId">The user who logged in.</param>
    /// <param name="knownSince">The session's <see cref="Persistence.Models.SessionDbo.DeviceKnownSince" />.</param>
    public void Remember(HttpResponse response, uint userId, DateTime? knownSince)
        => response.Cookies.Append(GetCookieName(userId),
                                   GetValue(userId, (knownSince ?? DateTime.MinValue).Ticks.ToString(CultureInfo.InvariantCulture)),
                                   SessionService.CreateCookieOptions(Lifetime));

    /// <summary>
    ///     Makes the device a new one again.
    /// </summary>
    public void Forget(HttpResponse response, uint userId)
        => response.Cookies.Delete(GetCookieName(userId), SessionService.CreateCookieOptions(null));

    /// <summary>
    ///     A cookie per user, so users who share a browser keep theirs. It starts with the session cookie's name, whose <c>__Host-</c> prefix sets the same rules.
    /// </summary>
    private string GetCookieName(uint userId)
        => $"{sessions.CookieName}_device_{userId}";

    private string GetValue(uint userId, string time)
        => $"{time}.{Sign($"known-device:{userId}:{time}")}";

    private string Sign(string text)
        => WebEncoders.Base64UrlEncode(HMACSHA256.HashData(_key ?? throw new InvalidOperationException("The key of the device cookies isn't loaded yet."),
                                                           Encoding.UTF8.GetBytes(text)));

    private static bool IsSame(string value, string expected)
        => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(expected));
}