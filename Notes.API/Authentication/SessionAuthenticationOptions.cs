using Microsoft.AspNetCore.Authentication;

namespace Notes.API.Authentication;

public class SessionAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>
    ///     True for the <see cref="SessionSchemes.Device" /> scheme: the token comes from the Authorization header and only device sessions are accepted.
    ///     Otherwise the token comes from the session cookie and only web and app sessions are accepted.
    /// </summary>
    public bool IsDevice { get; set; }
}