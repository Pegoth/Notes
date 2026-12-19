using Notes.API.Models.Requests.Connections.Sub;
using Notes.API.Utils;

namespace Notes.API.Models.Requests.Connections;

public class AccessTokenCreateRequest
{
    [ConnectionName]
    public required string Name { get; set; }

    [ConnectionPermissions]
    public required ConnectionPermissionsData Permissions { get; set; }
}
