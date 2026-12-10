using Notes.API.Utils;

namespace Notes.API.Models.Requests.Admin;

/// <summary>
///     Only the properties that are set are changed.
/// </summary>
public class AdminUserUpdateRequest
{
    [UserName]
    public string? UserName { get; set; }

    public bool? IsAdmin { get; set; }
}