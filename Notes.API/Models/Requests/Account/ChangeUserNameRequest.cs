using System.ComponentModel.DataAnnotations;
using Notes.API.Utils;

namespace Notes.API.Models.Requests.Account;

public class ChangeUserNameRequest
{
    [UserName]
    public required string NewUserName { get; set; }

    /// <summary>
    ///     The current password.
    /// </summary>
    [MaxLength(256)]
    public required string Password { get; set; }
}