using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<UserDbo>
{
    public void Configure(EntityTypeBuilder<UserDbo> builder)
    {
        builder.HasIndex(u => u.NormalizedUserName).IsUnique();

        builder.Property(u => u.SyncRevision).HasDefaultValue(0L);
        builder.Property(u => u.PurgedRevision).HasDefaultValue(0L);
    }
}