using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     What a version did to one group.
/// </summary>
public class VersionGroupDbo
{
    /// <summary>
    ///     Never reused (AUTOINCREMENT), so it gives the order of a group's changes.
    /// </summary>
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    public long VersionId { get; set; }

    public Guid GroupId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this change.
    /// </summary>
    public long Revision { get; set; }

    public VersionChangeKind Kind { get; set; }

    /// <summary>
    ///     The group before the version. Null when it was created or restored.
    /// </summary>
    public GroupSnapshot? Before { get; set; }

    /// <summary>
    ///     The group after the version. Null when it was deleted.
    /// </summary>
    public GroupSnapshot? After { get; set; }

    public virtual VersionDbo? Version { get; set; }

    public virtual GroupDbo? Group { get; set; }
}