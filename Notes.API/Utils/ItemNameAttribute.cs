using System.ComponentModel.DataAnnotations;

namespace Notes.API.Utils;

/// <summary>
///     The name of a connection or a passkey: 1 to 100 characters after trimming, without control characters. Null passes, so combine it with required.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class ItemNameAttribute() : ValidationAttribute("The name must be 1 to 100 characters long and must not contain control characters.")
{
    public const int MaxLength = 100;

    public override bool IsValid(object? value)
        => value switch
        {
            null       => true,
            string str => str.Trim() is { Length: > 0 and <= MaxLength } trimmed && !trimmed.Any(char.IsControl),
            _          => false
        };
}