using System.ComponentModel.DataAnnotations;

namespace Notes.Persistence.Models;

public class StateStorageDbo
{
    [Key]
    public required string Key { get; set; }

    public string? Value { get; set; }
}