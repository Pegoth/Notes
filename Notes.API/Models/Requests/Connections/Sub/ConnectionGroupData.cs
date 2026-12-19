using Notes.Persistence.Models.Enums;

namespace Notes.API.Models.Requests.Connections.Sub;

public class ConnectionGroupData
{
    public required Guid GroupId { get; set; }

    public required GroupAccess Access { get; set; }
}
