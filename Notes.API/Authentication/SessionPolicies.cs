namespace Notes.API.Authentication;

public static class SessionPolicies
{
    /// <summary>
    ///     A web or app session. The default policy.
    /// </summary>
    public const string Session = nameof(Session);

    /// <summary>
    ///     A widget device session.
    /// </summary>
    public const string Device = nameof(Device);

    /// <summary>
    ///     An admin's web or app session that was reauthenticated recently (<see cref="FreshSessionRequirement" />).
    /// </summary>
    public const string Admin = nameof(Admin);
}