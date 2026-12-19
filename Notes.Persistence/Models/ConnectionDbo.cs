using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Notes.Persistence.Models.Enums;

namespace Notes.Persistence.Models;

/// <summary>
///     A connected AI app and what it may do. Its session holds the name, the expiry and the last use, and deleting the session disconnects it.
/// </summary>
public class ConnectionDbo
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public uint SessionId { get; set; }

    /// <summary>
    ///     The OAuth client. Null for access tokens.
    /// </summary>
    [MaxLength(100)]
    public string? ClientId { get; set; }

    /// <summary>
    ///     The OpenIddict authorization that the connection's OAuth tokens belong to. Null for access tokens.
    /// </summary>
    [MaxLength(100)]
    public string? AuthorizationId { get; set; }

    public List<ConnectionAction> Actions { get; set; } = [];

    /// <summary>
    ///     The access to groups without a row in <see cref="Groups" />, such as those created later.
    /// </summary>
    public GroupAccess OtherGroups { get; set; }

    /// <summary>
    ///     The access to notes without a group.
    /// </summary>
    public GroupAccess Ungrouped { get; set; }

    public virtual SessionDbo? Session { get; set; }

    public virtual ICollection<ConnectionGroupDbo> Groups { get; set; } = [];
}
