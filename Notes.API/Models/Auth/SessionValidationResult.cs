namespace Notes.API.Models.Auth;

/// <param name="Session">The valid session.</param>
/// <param name="Renewed">True when the expiry slid during this validation, so the cookie must be issued again.</param>
public sealed record SessionValidationResult(SessionInfo Session, bool Renewed);