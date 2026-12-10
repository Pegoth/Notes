using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Converters;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class NoteConfiguration : IEntityTypeConfiguration<NoteDbo>
{
    public void Configure(EntityTypeBuilder<NoteDbo> builder)
    {
        builder.HasIndex(n => new
        {
            n.UserId,
            n.Revision
        });

        builder.Property(n => n.Title).HasDefaultValue("");

        builder.Property(n => n.Items)
               .HasConversion<ChecklistItemsConverter, ChecklistItemsComparer>();

        builder.HasOne(n => n.User)
               .WithMany(u => u.Notes)
               .HasForeignKey(n => n.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(n => n.Group)
               .WithMany(g => g.Notes)
               .HasForeignKey(n => n.GroupId)
               .OnDelete(DeleteBehavior.SetNull);
    }
}