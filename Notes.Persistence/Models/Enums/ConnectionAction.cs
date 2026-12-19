namespace Notes.Persistence.Models.Enums;

/// <summary>
///     What a connected AI app may do beside reading. Stored as numbers: append only.
/// </summary>
public enum ConnectionAction
{
    CreateNotes,

    /// <summary>
    ///     Includes <see cref="TickEntries" />.
    /// </summary>
    EditNotes,
    TickEntries,

    /// <summary>
    ///     Move notes between groups, pin and reorder them.
    /// </summary>
    OrganizeNotes,
    DeleteNotes,
    ViewHistory,

    /// <summary>
    ///     Includes <see cref="ViewHistory" />.
    /// </summary>
    RestoreVersions,

    /// <summary>
    ///     Create, rename, hide and reorder groups.
    /// </summary>
    ManageGroups,
    DeleteGroups
}
