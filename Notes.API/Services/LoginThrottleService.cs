using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Notes.API.Models.Configs;

namespace Notes.API.Services;

/// <summary>
///     Counts failed password checks per normalized user name, known or not, and locks the name out after too many.
///     Those from the user's own sessions and known devices have a count of their own (<see cref="KnownDeviceService" />).
///     Wrong two-factor codes are counted the same way, per user (<see cref="TwoFactorService" />).
/// </summary>
public class LoginThrottleService(IMemoryCache cache, IOptionsMonitor<AuthConfig> config, TimeProvider time)
{
    public const int DefaultMaxFailedLogins = 5;
    public const int DefaultLockoutMinutes  = 15;

    private readonly Lock _lock = new();

    private int MaxFailures => config.CurrentValue.MaxFailedLogins ?? DefaultMaxFailedLogins;

    private TimeSpan Window => TimeSpan.FromMinutes(config.CurrentValue.LockoutMinutes ?? DefaultLockoutMinutes);

    /// <summary>
    ///     Starts a check. It counts as a failure right away, so checks that run at the same time can't pass the limit together. Call <see cref="Reset" /> when it succeeds.
    /// </summary>
    /// <param name="key">The user name, normalized with <see cref="Persistence.Models.UserDbo.Normalize" />, or another key in lower case, which can't equal one.</param>
    /// <param name="retryAfter">When locked out, how long until the oldest counted failure leaves the window.</param>
    /// <returns>False when the key had <c>Auth:MaxFailedLogins</c> failures within the last <c>Auth:LockoutMinutes</c>.</returns>
    public bool TryStart(string key, out TimeSpan retryAfter)
    {
        lock (_lock)
        {
            var failures = GetFailures(key) ?? [];
            if (failures.Count >= MaxFailures)
            {
                retryAfter = failures[0] + Window - time.GetUtcNow();
                return false;
            }

            failures.Add(time.GetUtcNow());
            cache.Set(GetCacheKey(key), failures, Window);

            retryAfter = TimeSpan.Zero;
            return true;
        }
    }

    /// <summary>
    ///     Forgets the failures of the key.
    /// </summary>
    public void Reset(string key)
    {
        lock (_lock)
        {
            cache.Remove(GetCacheKey(key));
        }
    }

    /// <summary>
    ///     The failures still inside the window, oldest first. Must be called inside the lock.
    /// </summary>
    private List<DateTimeOffset>? GetFailures(string key)
    {
        if (!cache.TryGetValue(GetCacheKey(key), out List<DateTimeOffset>? failures) || failures is null)
            return null;

        var start = time.GetUtcNow() - Window;
        failures.RemoveAll(f => f <= start);

        return failures;
    }

    private static string GetCacheKey(string key)
        => $"login-failures:{key}";
}