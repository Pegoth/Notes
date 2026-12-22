using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notes.Persistence.Models;

public class UserDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    [MaxLength(64)]
    public required string UserName { get; set; }

    [MaxLength(64)]
    public required string NormalizedUserName { get; set; }

    public required string PasswordHash { get; set; }

    public bool IsAdmin { get; set; }

    /// <summary>
    ///     The latest revision assigned to any of the user's groups or notes.
    /// </summary>
    public long SyncRevision { get; set; }

    /// <summary>
    ///     The highest revision of a purged tombstone. Clients with an older cursor must do a full sync.
    /// </summary>
    public long PurgedRevision { get; set; }

    /// <summary>
    ///     The oldest version id kept by the last history trim. Older versions are gone.
    /// </summary>
    public long HistoryFloor { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? PasswordChangedAt { get; set; }

    /// <summary>
    ///     Null while two-factor authentication is off.
    /// </summary>
    public virtual TwoFactorDbo? TwoFactor { get; set; }

    public virtual ICollection<SessionDbo> Sessions { get; set; } = [];

    public virtual ICollection<GroupDbo> Groups { get; set; } = [];

    public virtual ICollection<NoteDbo> Notes { get; set; } = [];

    public virtual ICollection<DashboardDbo> Dashboards { get; set; } = [];

    public virtual ICollection<NoticeDbo> Notices { get; set; } = [];

    public virtual ICollection<PasskeyDbo> Passkeys { get; set; } = [];

    public static string Normalize(string userName)
        => userName.Trim().ToUpperInvariant();
}