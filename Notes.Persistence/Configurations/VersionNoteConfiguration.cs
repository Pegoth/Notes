using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class VersionNoteConfiguration : IEntityTypeConfiguration<VersionNoteDbo>
{
    public void Configure(EntityTypeBuilder<VersionNoteDbo> builder)
    {
        builder.HasIndex(c => new
                {
                    c.VersionId,
                    c.NoteId
                })
               .IsUnique();

        // Finds a note's latest change
        builder.HasIndex(c => new
        {
            c.NoteId,
            c.Id
        });

        builder.ComplexProperty(c => c.Before);
        builder.ComplexProperty(c => c.After);

        builder.HasOne(c => c.Version)
               .WithMany(v => v.Notes)
               .HasForeignKey(c => c.VersionId)
               .OnDelete(DeleteBehavior.Cascade);

        // Maintenance purges a tombstone only once no version has its note, so this deletes none of them
        builder.HasOne(c => c.Note)
               .WithMany()
               .HasForeignKey(c => c.NoteId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}