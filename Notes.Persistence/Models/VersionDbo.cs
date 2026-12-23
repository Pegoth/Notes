using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     What one session changed in the user's notes and groups in one go, like a commit. Changes that follow closely are added to the user's newest version, so only
///     that one ever changes.
/// </summary>
public class VersionDbo
{
    /// <summary>
    ///     Never reused (AUTOINCREMENT), so it gives the order of the versions.
    /// </summary>
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    public uint UserId { get; set; }

    /// <summary>
    ///     The revision of the push that last wrote this version, in the user's sync revisions. A push writes at most one version.
    /// </summary>
    public long Revision { get; set; }

    /// <summary>
    ///     The session that made the version. Null once the session is gone.
    /// </summary>
    public uint? SessionId { get; set; }

    public SessionKind? SessionKind { get; set; }

    /// <summary>
    ///     A copy of the session's device name, so the version keeps it after the session is gone.
    /// </summary>
    [MaxLength(100)]
    public string? DeviceName { get; set; }

    /// <summary>
    ///     A copy of the session's user agent.
    /// </summary>
    [MaxLength(512)]
    public string? UserAgent { get; set; }

    /// <summary>
    ///     The other user who changed the shared notes of this version. It has no session or device then: those are nobody else's business. Null for the user's own changes,
    ///     and once the account is gone.
    /// </summary>
    public uint? AuthorId { get; set; }

    /// <summary>
    ///     A copy of the other user's name, so the version keeps it.
    /// </summary>
    [MaxLength(64)]
    public string? AuthorName { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>
    ///     The last change added to this version.
    /// </summary>
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    ///     The number of <see cref="Notes" /> that aren't <see cref="VersionChangeKind.Unchanged" />. A version without any note or group left isn't shown.
    /// </summary>
    public int NoteCount { get; set; }

    /// <summary>
    ///     The number of <see cref="Groups" /> that aren't <see cref="VersionChangeKind.Unchanged" />.
    /// </summary>
    public int GroupCount { get; set; }

    public virtual UserDbo? User { get; set; }

    public virtual SessionDbo? Session { get; set; }

    public virtual UserDbo? Author { get; set; }

    public virtual ICollection<VersionNoteDbo> Notes { get; set; } = [];

    public virtual ICollection<VersionGroupDbo> Groups { get; set; } = [];
}