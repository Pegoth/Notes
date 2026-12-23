using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Notes.Persistence.Converters;

/// <summary>
///     Random ids, for rows whose number would tell something: with ids that count up, a user could see from their own whether another user's row was made in between.
/// </summary>
public class RandomIdGenerator : ValueGenerator<uint>
{
    public override bool GeneratesTemporaryValues => false;

    public override uint Next(EntityEntry entry)
        => (uint) RandomNumberGenerator.GetInt32(1, int.MaxValue);
}
