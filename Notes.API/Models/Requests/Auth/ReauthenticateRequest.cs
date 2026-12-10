using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Auth;

public class ReauthenticateRequest
{
    [MaxLength(256)]
    public required string Password { get; set; }
}