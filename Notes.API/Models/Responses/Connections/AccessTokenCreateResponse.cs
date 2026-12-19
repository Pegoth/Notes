using Notes.API.Models.Responses.Connections.Sub;

namespace Notes.API.Models.Responses.Connections;

public class AccessTokenCreateResponse
{
    public required ConnectionData Connection { get; set; }

    /// <summary>
    ///     Shown only once: the server keeps just its hash.
    /// </summary>
    public required string Token { get; set; }
}
