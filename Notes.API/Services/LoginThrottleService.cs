using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Notes.API.Models.Configs;

namespace Notes.API.Services;

/// <summary>
///     Counts failed password checks per normalized user name, known or not, and locks the name out after too many.
/// </summary>
public class LoginThrottleService(IMemoryCache cache, IOptionsMonitor<AuthConfig> config, TimeProvider time)
{
    public const int DefaultMaxFailedLogins = 5;
    public const int DefaultLockoutMinutes  = 15;

    private readonly Lock _lock = new();

    private int MaxFailures => config.CurrentValue.MaxFailedLogins ?? DefaultMaxFailedLogins;

    private TimeSpan Window => TimeSpan.FromMinutes(config.CurrentValue.LockoutMinutes ?? DefaultLockoutMinutes);

    /// <summary>
    ///     True when the user name had <c>Auth:MaxFailedLogins</c> failures within the last <c>Auth:LockoutMinutes</c>.
    /// </summary>
    /// <param name="normalizedUserName">The user name, normalized with <see cref="Persistence.Models.UserDbo.Normalize" />.</param>
    /// <param name="retryAfter">How long until the oldest counted failure leaves the window.</param>
    public bool IsLockedOut(string normalizedUserName, out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;

        lock (_lock)
        {
            var failures = GetFailures(normalizedUserName);
            if (failures is null || failures.Count < MaxFailures)
                return false;

            retryAfter = failures[0] + Window - time.GetUtcNow();
            return true;
        }
    }

    public void RecordFailure(string normalizedUserName)
    {
        lock (_lock)
        {
            var failures = GetFailures(normalizedUserName) ?? [];
            failures.Add(time.GetUtcNow());

            // Only the newest failures matter for the lockout
            if (failures.Count > MaxFailures)
                failures.RemoveRange(0, failures.Count - MaxFailures);

            cache.Set(GetCacheKey(normalizedUserName), failures, Window);
        }
    }

    public void Reset(string normalizedUserName)
    {
        lock (_lock)
        {
            cache.Remove(GetCacheKey(normalizedUserName));
        }
    }

    /// <summary>
    ///     The failures still inside the window, oldest first. Must be called inside the lock.
    /// </summary>
    private List<DateTimeOffset>? GetFailures(string normalizedUserName)
    {
        if (!cache.TryGetValue(GetCacheKey(normalizedUserName), out List<DateTimeOffset>? failures) || failures is null)
            return null;

        var start = time.GetUtcNow() - Window;
        failures.RemoveAll(f => f <= start);

        return failures;
    }

    private static string GetCacheKey(string normalizedUserName)
        => $"login-failures:{normalizedUserName}";
}