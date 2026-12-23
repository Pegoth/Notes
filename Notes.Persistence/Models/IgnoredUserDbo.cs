using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Notes.Persistence.Models;

/// <summary>
///     Someone whose invitations a user doesn't want.
/// </summary>
public class IgnoredUserDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public uint Id { get; set; }

    public uint UserId { get; set; }

    public uint IgnoredUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual UserDbo? User { get; set; }

    public virtual UserDbo? IgnoredUser { get; set; }
}