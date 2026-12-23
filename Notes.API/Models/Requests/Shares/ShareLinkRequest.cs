namespace Notes.API.Models.Requests.Shares;

/// <summary>
///     Names a link by its secret part. It is sent in a body, because addresses end up in logs.
/// </summary>
public class ShareLinkRequest
{
    public required string Token { get; set; }
}