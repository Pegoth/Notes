using System.ComponentModel.DataAnnotations;

namespace Notes.Persistence.Models;

/// <summary>
///     A group at one moment.
/// </summary>
public class GroupSnapshot
{
    [MaxLength(100)]
    public required string Name { get; set; }

    public bool HiddenFromHome { get; set; }

    [MaxLength(256)]
    public required string SortKey { get; set; }
}