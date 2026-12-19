namespace Notes.API.Models.Configs;

public class AuthConfig
{
    public string? CookieName { get; set; }

    public int? WebSessionDays { get; set; }

    public int? AppSessionDays { get; set; }

    public int? DeviceSessionDays { get; set; }

    public int? ConnectorSessionDays { get; set; }

    public int? ReauthenticationMinutes { get; set; }

    public int? SessionCacheSeconds { get; set; }

    public int? MaxFailedLogins { get; set; }

    public int? LockoutMinutes { get; set; }

    public void Validate()
    {
        if (CookieName is not null && string.IsNullOrWhiteSpace(CookieName))
            throw new InvalidOperationException("Auth:CookieName must not be empty.");

        if (WebSessionDays is <= 0)
            throw new InvalidOperationException("Auth:WebSessionDays must be a positive integer.");

        if (AppSessionDays is <= 0)
            throw new InvalidOperationException("Auth:AppSessionDays must be a positive integer.");

        if (DeviceSessionDays is <= 0)
            throw new InvalidOperationException("Auth:DeviceSessionDays must be a positive integer.");

        if (ConnectorSessionDays is <= 0)
            throw new InvalidOperationException("Auth:ConnectorSessionDays must be a positive integer.");

        if (ReauthenticationMinutes is <= 0)
            throw new InvalidOperationException("Auth:ReauthenticationMinutes must be a positive integer.");

        if (SessionCacheSeconds is < 0)
            throw new InvalidOperationException("Auth:SessionCacheSeconds must not be negative.");

        if (MaxFailedLogins is <= 0)
            throw new InvalidOperationException("Auth:MaxFailedLogins must be a positive integer.");

        if (LockoutMinutes is <= 0)
            throw new InvalidOperationException("Auth:LockoutMinutes must be a positive integer.");
    }
}