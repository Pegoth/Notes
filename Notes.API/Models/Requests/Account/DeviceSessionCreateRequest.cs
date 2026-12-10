using System.ComponentModel.DataAnnotations;

namespace Notes.API.Models.Requests.Account;

public class DeviceSessionCreateRequest
{
    [MaxLength(100)]
    public required string DeviceName { get; set; }
}