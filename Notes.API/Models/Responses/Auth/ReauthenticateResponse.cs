namespace Notes.API.Models.Responses.Auth;

public class ReauthenticateResponse
{
    /// <summary>
    ///     Admin actions are allowed until then without asking for the password again.
    /// </summary>
    public required DateTime ValidUntil { get; set; }
}