using Microsoft.AspNetCore.Authorization;

namespace Notes.API.Authentication;

/// <summary>
///     The session was reauthenticated within <c>Auth:ReauthenticationMinutes</c>. When this is the only failed requirement, the response is 403 <c>ReauthenticationRequired</c>.
/// </summary>
public class FreshSessionRequirement : IAuthorizationRequirement;