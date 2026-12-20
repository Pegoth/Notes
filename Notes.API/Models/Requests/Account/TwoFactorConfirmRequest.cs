using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Account;

/// <summary>
///     What turning two-factor authentication off and replacing the recovery codes need.
/// </summary>
public class TwoFactorConfirmRequest
{
    [MaxLength(256)]
    public required string Password { get; set; }

    /// <summary>
    ///     A code of the authenticator app or a recovery code.
    /// </summary>
    [MaxLength(32)]
    public required string Code { get; set; }
}