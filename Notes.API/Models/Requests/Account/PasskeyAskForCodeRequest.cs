namespace Notes.API.Models.Requests.Account;

public class PasskeyAskForCodeRequest : TwoFactorConfirmRequest
{
    /// <summary>
    ///     Whether a login with a passkey also needs a two-factor code.
    /// </summary>
    public required bool AskForCode { get; set; }
}