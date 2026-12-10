namespace Notes.API.Models.Responses.Account;

public class DeviceSessionCreateResponse
{
    public required uint SessionId { get; set; }

    /// <summary>
    ///     Sent as <c>Authorization: Device &lt;token&gt;</c>. Returned only once.
    /// </summary>
    public required string Token { get; set; }

    public required DateTime ExpiresAt { get; set; }
}