using System.ComponentModel.DataAnnotations;

namespace Notes.Persistence.Models;

/// <summary>
///     An unused recovery code of a user with two-factor authentication. Using the code deletes the row.
/// </summary>
public class RecoveryCodeDbo
{
    public uint UserId { get; set; }

    /// <summary>
    ///     The SHA-256 of the code.
    /// </summary>
    [MaxLength(32)]
    public required byte[] CodeHash { get; set; }

    public virtual TwoFactorDbo? TwoFactor { get; set; }
}