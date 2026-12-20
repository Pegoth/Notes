using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class TwoFactorConfiguration : IEntityTypeConfiguration<TwoFactorDbo>
{
    public void Configure(EntityTypeBuilder<TwoFactorDbo> builder)
        => builder.HasOne(t => t.User)
                  .WithOne(u => u.TwoFactor)
                  .HasForeignKey<TwoFactorDbo>(t => t.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
}