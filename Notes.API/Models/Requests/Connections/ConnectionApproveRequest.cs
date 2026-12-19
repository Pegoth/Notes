using System.ComponentModel.DataAnnotations;
using Notes.API.Models.Requests.Connections.Sub;
using Notes.API.Utils;

namespace Notes.API.Models.Requests.Connections;

/// <summary>
///     Approves the OAuth request with these parameters.
/// </summary>
public class ConnectionApproveRequest
{
    [MaxLength(100)]
    public required string ClientId { get; set; }

    [MaxLength(2000)]
    public required string RedirectUri { get; set; }

    [MaxLength(128)]
    public required string CodeChallenge { get; set; }

    [ConnectionName]
    public required string Name { get; set; }

    [ConnectionPermissions]
    public required ConnectionPermissionsData Permissions { get; set; }
}
