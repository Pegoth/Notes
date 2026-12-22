using System.ComponentModel.DataAnnotations;
using Notes.API.Models.Requests.Auth.Sub;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Requests.Auth;

public class PasskeyLoginRequest
{
    public required PasskeyAnswerData Passkey { get; set; }

    /// <summary>
    ///     A code of the authenticator app or a recovery code, for users with two-factor authentication who didn't turn the question off. Without it they get 403
    ///     <c>TwoFactorRequired</c>, and the same answer of the passkey can be sent again with the code.
    /// </summary>
    [MaxLength(32)]
    public string? Code { get; set; }

    /// <summary>
    ///     Web in the browser, App inside the Android app. Device is not allowed here.
    /// </summary>
    public required SessionKind Kind { get; set; }

    /// <summary>
    ///     The device name reported by the Android app.
    /// </summary>
    [MaxLength(100)]
    public string? DeviceName { get; set; }
}