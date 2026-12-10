namespace Notes.API.Utils;

public static class RateLimitPolicies
{
    /// <summary>
    ///     Per-IP limit for endpoints that check a password.
    /// </summary>
    public const string Login = "login";
}