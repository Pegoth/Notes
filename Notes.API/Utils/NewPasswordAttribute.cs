using System.ComponentModel.DataAnnotations;

namespace Notes.API.Utils;

/// <summary>
///     A password being set: 8 to 256 characters. Null passes, so combine it with required.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class NewPasswordAttribute() : ValidationAttribute($"The password must be {MinLength} to {MaxLength} characters long.")
{
    public const int MinLength = 8;
    public const int MaxLength = 256;

    public override bool IsValid(object? value)
        => value switch
        {
            null       => true,
            string str => str.Length is >= MinLength and <= MaxLength,
            _          => false
        };
}