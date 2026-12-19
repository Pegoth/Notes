namespace Notes.API.Models.Responses.Account;

public class TwoFactorSetupResponse
{
    /// <summary>
    ///     The new key in base32, to type into the authenticator app.
    /// </summary>
    public required string Key { get; set; }

    /// <summary>
    ///     The <c>otpauth://</c> address with the key, to show as a QR code.
    /// </summary>
    public required string Uri { get; set; }
}