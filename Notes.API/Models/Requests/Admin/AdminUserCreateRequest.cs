using Notes.API.Utils;

namespace Notes.API.Models.Requests.Admin;

public class AdminUserCreateRequest
{
    [UserName]
    public required string UserName { get; set; }

    [NewPassword]
    public required string Password { get; set; }

    public required bool IsAdmin { get; set; }
}