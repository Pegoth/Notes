namespace Notes.Persistence.Models.Enums;

/// <summary>
///     How far a connected AI app gets in a group. Stored as numbers: append only.
/// </summary>
public enum GroupAccess
{
    /// <summary>
    ///     The group and its notes look like they don't exist.
    /// </summary>
    None,
    Read,

    /// <summary>
    ///     Everything the connection's actions allow.
    /// </summary>
    Full
}
