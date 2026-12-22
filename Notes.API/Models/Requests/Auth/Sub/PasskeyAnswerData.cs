using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Auth.Sub;

/// <summary>
///     What a browser got from a passkey.
/// </summary>
public class PasskeyAnswerData
{
    /// <summary>
    ///     The id of the options it answers.
    /// </summary>
    [MaxLength(64)]
    public required string Id { get; set; }

    /// <summary>
    ///     The browser's <c>PublicKeyCredential</c> as JSON.
    /// </summary>
    [MaxLength(65536)]
    public required string Credential { get; set; }
}