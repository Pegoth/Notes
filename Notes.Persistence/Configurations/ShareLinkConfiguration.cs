using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class ShareLinkConfiguration : IEntityTypeConfiguration<ShareLinkDbo>
{
    public void Configure(EntityTypeBuilder<ShareLinkDbo> builder)
    {
        builder.HasIndex(l => l.Token).IsUnique();

        builder.HasOne(l => l.Note)
               .WithMany(n => n.ShareLinks)
               .HasForeignKey(l => l.NoteId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}