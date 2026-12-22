using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Account;

/// <summary>
///     What adding a passkey needs.
/// </summary>
public class PasskeyOptionsRequest
{
    [MaxLength(256)]
    public required string Password { get; set; }

    /// <summary>
    ///     A code of the authenticator app or a recovery code. Required while two-factor authentication is on.
    /// </summary>
    [MaxLength(32)]
    public string? Code { get; set; }
}