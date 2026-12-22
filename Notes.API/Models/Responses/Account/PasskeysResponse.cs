using Notes.API.Models.Responses.Account.Sub;

namespace Notes.API.Models.Responses.Account;

public class PasskeysResponse
{
    /// <summary>
    ///     False when the server has turned passkeys off (<c>DISABLE_PASSKEYS</c>). The list is empty then, but the passkeys are kept.
    /// </summary>
    public required bool Enabled { get; set; }

    /// <summary>
    ///     Whether a login with a passkey also needs a two-factor code. Null while two-factor authentication is off.
    /// </summary>
    public bool? AsksForCode { get; set; }

    /// <summary>
    ///     In the order they were added.
    /// </summary>
    public required PasskeyData[] Passkeys { get; set; }
}