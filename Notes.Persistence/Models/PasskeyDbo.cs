using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notes.Persistence.Models;

/// <summary>
///     The public half of a passkey, which a user logs in with instead of the password. The other half never leaves the device or password manager that made it.
/// </summary>
public class PasskeyDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    public uint UserId { get; set; }

    /// <summary>
    ///     The id that the authenticator gave it.
    /// </summary>
    [MaxLength(1023)]
    public required byte[] CredentialId { get; set; }

    /// <summary>
    ///     The public key in the COSE format.
    /// </summary>
    public required byte[] PublicKey { get; set; }

    /// <summary>
    ///     The authenticator's counter at the last use, which only grows. 0 for authenticators that don't count, such as those that sync their passkeys.
    /// </summary>
    public uint SignCount { get; set; }

    /// <summary>
    ///     How browsers can reach the authenticator, such as <c>internal</c> or <c>hybrid</c>. A hint for them.
    /// </summary>
    public List<string> Transports { get; set; } = [];

    /// <summary>
    ///     True when the authenticator may sync it to other devices. It never changes.
    /// </summary>
    public bool IsBackupEligible { get; set; }

    [MaxLength(100)]
    public required string Name { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? LastUsedAt { get; set; }

    /// <summary>
    ///     The <see cref="SessionDbo.GetDeviceTime" /> of the device that added it, so it goes when the user says that the device isn't theirs, or lost it.
    /// </summary>
    public DateTime DeviceTime { get; set; }

    public virtual UserDbo? User { get; set; }
}