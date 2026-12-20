using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class VersionGroupConfiguration : IEntityTypeConfiguration<VersionGroupDbo>
{
    public void Configure(EntityTypeBuilder<VersionGroupDbo> builder)
    {
        builder.HasIndex(c => new
                {
                    c.VersionId,
                    c.GroupId
                })
               .IsUnique();

        // Finds a group's latest change
        builder.HasIndex(c => new
        {
            c.GroupId,
            c.Id
        });

        builder.ComplexProperty(c => c.Before);
        builder.ComplexProperty(c => c.After);

        builder.HasOne(c => c.Version)
               .WithMany(v => v.Groups)
               .HasForeignKey(c => c.VersionId)
               .OnDelete(DeleteBehavior.Cascade);

        // As for notes: the tombstone stays while a version has its group
        builder.HasOne(c => c.Group)
               .WithMany()
               .HasForeignKey(c => c.GroupId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}