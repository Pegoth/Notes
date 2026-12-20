using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class NoteVersionConfiguration : IEntityTypeConfiguration<NoteVersionDbo>
{
    public void Configure(EntityTypeBuilder<NoteVersionDbo> builder)
    {
        builder.HasIndex(v => new
        {
            v.UserId,
            v.Revision
        });

        // Finds a note's latest version
        builder.HasIndex(v => new
        {
            v.NoteId,
            v.Id
        });

        builder.Property(v => v.Title).HasDefaultValue("");

        builder.HasOne(v => v.User)
               .WithMany()
               .HasForeignKey(v => v.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // Maintenance purges a tombstone only once its note has no versions left, so this deletes none of them
        builder.HasOne(v => v.Note)
               .WithMany()
               .HasForeignKey(v => v.NoteId)
               .OnDelete(DeleteBehavior.Cascade);

        // The device name and user agent are copied, so the version keeps its label
        builder.HasOne(v => v.Session)
               .WithMany()
               .HasForeignKey(v => v.SessionId)
               .OnDelete(DeleteBehavior.SetNull);
    }
}