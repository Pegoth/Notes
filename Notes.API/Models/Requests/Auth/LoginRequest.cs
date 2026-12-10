using System.ComponentModel.DataAnnotations;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Requests.Auth;

public class LoginRequest
{
    [MaxLength(256)]
    public required string UserName { get; set; }

    [MaxLength(256)]
    public required string Password { get; set; }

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