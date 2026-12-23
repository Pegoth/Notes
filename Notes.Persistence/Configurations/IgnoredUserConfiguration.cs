using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class IgnoredUserConfiguration : IEntityTypeConfiguration<IgnoredUserDbo>
{
    public void Configure(EntityTypeBuilder<IgnoredUserDbo> builder)
    {
        builder.HasIndex(i => new
                {
                    i.UserId,
                    i.IgnoredUserId
                })
               .IsUnique();

        builder.HasOne(i => i.User)
               .WithMany()
               .HasForeignKey(i => i.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.IgnoredUser)
               .WithMany()
               .HasForeignKey(i => i.IgnoredUserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}