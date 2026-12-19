using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class RecoveryCodeConfiguration : IEntityTypeConfiguration<RecoveryCodeDbo>
{
    public void Configure(EntityTypeBuilder<RecoveryCodeDbo> builder)
    {
        builder.HasKey(c => new
        {
            c.UserId,
            c.CodeHash
        });

        builder.HasOne(c => c.TwoFactor)
               .WithMany(t => t.RecoveryCodes)
               .HasForeignKey(c => c.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}