namespace Notes.API.Models.Responses.Account;

public class TwoFactorResponse
{
    public required bool Enabled { get; set; }

    /// <summary>
    ///     Null while it is off.
    /// </summary>
    public DateTime? EnabledAt { get; set; }

    /// <summary>
    ///     How many recovery codes are still unused.
    /// </summary>
    public required int RecoveryCodesLeft { get; set; }
}