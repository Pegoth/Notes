namespace Notes.API.Models.Auth;

/// <param name="SessionId">The new session's id.</param>
/// <param name="Token">The token, given to the client only once. Only its hash is stored.</param>
/// <param name="ExpiresAt">When the session expires unless it is used.</param>
/// <param name="ReauthenticatedAt">The creation time for web and app sessions, null for device sessions.</param>
public sealed record SessionCreateResult(uint SessionId, string Token, DateTime ExpiresAt, DateTime? ReauthenticatedAt);