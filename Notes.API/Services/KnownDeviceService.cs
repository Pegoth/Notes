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
///     guesses passwords can't lock the user out. The cookie gives nothing else, so it stays after a logout.
///     It is an HMAC of the user's id, the same on each of their devices: the devices share one count anyway, so that collecting cookies gives no more guesses.
/// </summary>
public class KnownDeviceService(ISessionService sessions)
{
    private const int KeyBytes = 32;

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(365);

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
    ///     True when the user has logged in on the device before.
    /// </summary>
    public bool IsKnown(HttpRequest request, uint userId)
        => request.Cookies[GetCookieName(userId)] is {} value
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(GetValue(userId)));

    /// <summary>
    ///     Makes the device a known one, for a year from now.
    /// </summary>
    public void Remember(HttpResponse response, uint userId)
        => response.Cookies.Append(GetCookieName(userId), GetValue(userId), SessionService.CreateCookieOptions(Lifetime));

    /// <summary>
    ///     A cookie per user, so users who share a browser keep theirs. It starts with the session cookie's name, whose <c>__Host-</c> prefix sets the same rules.
    /// </summary>
    private string GetCookieName(uint userId)
        => $"{sessions.CookieName}_device_{userId}";

    private string GetValue(uint userId)
        => WebEncoders.Base64UrlEncode(HMACSHA256.HashData(_key ?? throw new InvalidOperationException("The key of the device cookies isn't loaded yet."),
                                                           Encoding.UTF8.GetBytes($"known-device:{userId}")));
}
