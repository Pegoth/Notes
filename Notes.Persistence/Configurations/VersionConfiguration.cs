using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class VersionConfiguration : IEntityTypeConfiguration<VersionDbo>
{
    public void Configure(EntityTypeBuilder<VersionDbo> builder)
    {
        builder.HasIndex(v => new
        {
            v.UserId,
            v.Revision
        });

        // Finds the user's newest version, and pages towards the oldest
        builder.HasIndex(v => new
        {
            v.UserId,
            v.Id
        });

        builder.HasOne(v => v.User)
               .WithMany()
               .HasForeignKey(v => v.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // The device name and user agent are copied, so the version keeps its label
        builder.HasOne(v => v.Session)
               .WithMany()
               .HasForeignKey(v => v.SessionId)
               .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(v => v.Author)
               .WithMany()
               .HasForeignKey(v => v.AuthorId)
               .OnDelete(DeleteBehavior.SetNull);
    }
}