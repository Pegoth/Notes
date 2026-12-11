using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class NoteEntryConfiguration : IEntityTypeConfiguration<NoteEntryDbo>
{
    public void Configure(EntityTypeBuilder<NoteEntryDbo> builder)
    {
        builder.HasKey(e => new
        {
            e.NoteId,
            e.Id
        });

        builder.HasOne(e => e.Note)
               .WithMany(n => n.Entries)
               .HasForeignKey(e => e.NoteId)
               .OnDelete(DeleteBehavior.Cascade);

        // The parent must be in the same note. ClientNoAction: deleting a note cascades through NoteId, and a push removes every entry
        // that left the tree itself, so the change tracker must not touch entries that were moved away from a removed parent.
        builder.HasOne<NoteEntryDbo>()
               .WithMany()
               .HasForeignKey(e => new
                {
                    e.NoteId,
                    e.ParentId
                })
               .HasPrincipalKey(e => new
                {
                    e.NoteId,
                    e.Id
                })
               .OnDelete(DeleteBehavior.ClientNoAction);
    }
}