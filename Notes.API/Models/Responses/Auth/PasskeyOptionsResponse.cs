namespace Notes.API.Models.Responses.Auth;

public class PasskeyOptionsResponse
{
    /// <summary>
    ///     Sent back with the answer. Works for 10 minutes, until an answer was accepted.
    /// </summary>
    public required string Id { get; set; }

    /// <summary>
    ///     The options for the browser as JSON (<c>PublicKeyCredentialCreationOptionsJSON</c> or <c>PublicKeyCredentialRequestOptionsJSON</c>).
    /// </summary>
    public required string Options { get; set; }
}