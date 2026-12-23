using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class ShareConfiguration : IEntityTypeConfiguration<ShareDbo>
{
    public void Configure(EntityTypeBuilder<ShareDbo> builder)
    {
        // Ending a sharing takes the owner's note out of it, and the recipient's note keeps the row
        builder.HasOne(s => s.Note)
               .WithMany(n => n.Shares)
               .HasForeignKey(s => s.NoteId)
               .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(s => s.RecipientNote)
               .WithOne(n => n.ReceivedShare)
               .HasForeignKey<ShareDbo>(s => s.RecipientNoteId)
               .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(s => s.Owner)
               .WithMany()
               .HasForeignKey(s => s.OwnerId)
               .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(s => s.Recipient)
               .WithMany()
               .HasForeignKey(s => s.RecipientId)
               .OnDelete(DeleteBehavior.SetNull);
    }
}