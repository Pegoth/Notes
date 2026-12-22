using System.ComponentModel.DataAnnotations;
using Notes.API.Models.Requests.Auth.Sub;

namespace Notes.API.Models.Requests.Auth;

public class ReauthenticateRequest
{
    /// <summary>
    ///     Required while two-factor authentication is off.
    /// </summary>
    [MaxLength(256)]
    public string? Password { get; set; }

    /// <summary>
    ///     A code of the authenticator app or a recovery code. Required instead of the password while two-factor authentication is on.
    /// </summary>
    [MaxLength(32)]
    public string? Code { get; set; }

    /// <summary>
    ///     The answer of one of the user's passkeys, instead of both.
    /// </summary>
    public PasskeyAnswerData? Passkey { get; set; }
}