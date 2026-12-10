using System.ComponentModel.DataAnnotations;

namespace Notes.API.Utils;

/// <summary>
///     A user name: 1 to 64 characters after trimming, without control characters. Null passes, so combine it with required.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class UserNameAttribute() : ValidationAttribute("The user name must be 1 to 64 characters long and must not contain control characters.")
{
    public const int MaxLength = 64;

    public override bool IsValid(object? value)
        => value switch
        {
            null       => true,
            string str => str.Trim() is { Length: > 0 and <= MaxLength } trimmed && !trimmed.Any(char.IsControl),
            _          => false
        };
}