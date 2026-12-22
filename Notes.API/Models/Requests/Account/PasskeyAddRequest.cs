using Notes.API.Models.Requests.Auth.Sub;
using Notes.API.Utils;

namespace Notes.API.Models.Requests.Account;

public class PasskeyAddRequest
{
    public required PasskeyAnswerData Passkey { get; set; }

    [ItemName]
    public required string Name { get; set; }
}