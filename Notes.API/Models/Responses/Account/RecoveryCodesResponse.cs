namespace Notes.API.Models.Responses.Account;

public class RecoveryCodesResponse
{
    /// <summary>
    ///     The new recovery codes. Only their hashes are stored, so they can't be shown again.
    /// </summary>
    public required string[] RecoveryCodes { get; set; }
}