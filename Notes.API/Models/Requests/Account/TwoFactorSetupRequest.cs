using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Account;

public class TwoFactorSetupRequest
{
    [MaxLength(256)]
    public required string Password { get; set; }
}