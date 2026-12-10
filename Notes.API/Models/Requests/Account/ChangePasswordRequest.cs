using System.ComponentModel.DataAnnotations;
using Notes.API.Utils;

namespace Notes.API.Models.Requests.Account;

public class ChangePasswordRequest
{
    [MaxLength(256)]
    public required string CurrentPassword { get; set; }

    [NewPassword]
    public required string NewPassword { get; set; }
}