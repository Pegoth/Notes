using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     A connection's access to one group.
/// </summary>
public class ConnectionGroupDbo
{
    public uint SessionId { get; set; }

    /// <summary>
    ///     Not a foreign key: the access also covers the note versions of a group that is gone.
    /// </summary>
    public Guid GroupId { get; set; }

    public GroupAccess Access { get; set; }

    public virtual ConnectionDbo? Connection { get; set; }
}
