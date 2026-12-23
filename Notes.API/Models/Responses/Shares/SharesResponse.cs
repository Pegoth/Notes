using Notes.API.Models.Responses.Shares.Sub;

namespace Notes.API.Models.Responses.Shares;

/// <summary>
///     Everything that the user shares.
/// </summary>
public class SharesResponse
{
    public required ShareData[] People { get; set; }

    /// <summary>
    ///     Whose invitations the user doesn't get.
    /// </summary>
    public required IgnoredUserData[] Ignored { get; set; }
}