using Notes.API.Utils;

namespace Notes.API.Models.Requests.Admin;

public class AdminPasswordResetRequest
{
    [NewPassword]
    public required string NewPassword { get; set; }
}