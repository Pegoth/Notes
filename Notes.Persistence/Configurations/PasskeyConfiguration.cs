using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class PasskeyConfiguration : IEntityTypeConfiguration<PasskeyDbo>
{
    public void Configure(EntityTypeBuilder<PasskeyDbo> builder)
    {
        builder.HasIndex(p => p.CredentialId).IsUnique();

        builder.HasOne(p => p.User)
               .WithMany(u => u.Passkeys)
               .HasForeignKey(p => p.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}