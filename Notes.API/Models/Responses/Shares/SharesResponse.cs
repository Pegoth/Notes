using Notes.API.Models.Responses.Shares.Sub;

namespace Notes.API.Models.Responses.Shares;

/// <summary>
///     Everything that the user shares.
/// </summary>
public class SharesResponse
{
    public required ShareData[] People { get; set; }

    public required ShareLinkData[] Links { get; set; }

    /// <summary>
    ///     Whether the server has public links. While they are turned off, those that exist don't work.
    /// </summary>
    public required bool PublicLinks { get; set; }

    /// <summary>
    ///     Whose invitations the user doesn't get.
    /// </summary>
    public required IgnoredUserData[] Ignored { get; set; }
}