using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notes.Persistence.Models;

/// <summary>
///     A user's two-factor authentication. It is on while the row exists.
/// </summary>
public class TwoFactorDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public uint UserId { get; set; }

    /// <summary>
    ///     The key shared with the authenticator app. Stored as is, because checking a code needs it: only <c>DATABASE_KEY</c> protects it.
    /// </summary>
    [MaxLength(20)]
    public required byte[] Secret { get; set; }

    /// <summary>
    ///     The time step of the last accepted code. Only later ones are accepted, so a code works once.
    /// </summary>
    public long LastStep { get; set; }

    public DateTime EnabledAt { get; set; }

    /// <summary>
    ///     True when the user turned off the code after a login with a passkey. In this row, so the question is back when two-factor authentication is turned on again.
    /// </summary>
    public bool PasskeysSkipCode { get; set; }

    public virtual UserDbo? User { get; set; }

    public virtual ICollection<RecoveryCodeDbo> RecoveryCodes { get; set; } = [];
}