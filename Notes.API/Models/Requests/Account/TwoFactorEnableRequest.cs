using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Account;

public class TwoFactorEnableRequest
{
    /// <summary>
    ///     A code the authenticator app shows for the key of the started setup.
    /// </summary>
    [MaxLength(32)]
    public required string Code { get; set; }

    /// <summary>
    ///     Also revokes every other session, connected AI apps included, except this session's children.
    /// </summary>
    public required bool LogOutOtherSessions { get; set; }
}