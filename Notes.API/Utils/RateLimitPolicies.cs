namespace Notes.API.Utils;

public static class RateLimitPolicies
{
    /// <summary>
    ///     Per-IP limit for endpoints that check a password.
    /// </summary>
    public const string Login = "login";

    /// <summary>
    ///     Per-user limit for sharing a note with a name, so nobody can flood others with invitations, or try many names.
    /// </summary>
    public const string Sharing = "sharing";
}