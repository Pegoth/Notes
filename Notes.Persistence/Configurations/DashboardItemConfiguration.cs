using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class DashboardItemConfiguration : IEntityTypeConfiguration<DashboardItemDbo>
{
    public void Configure(EntityTypeBuilder<DashboardItemDbo> builder)
    {
        builder.HasKey(i => new
        {
            i.DashboardId,
            i.Page,
            i.NoteId
        });

        // For the purge of the items of purged notes
        builder.HasIndex(i => i.NoteId);

        builder.HasOne(i => i.Dashboard)
               .WithMany(d => d.Items)
               .HasForeignKey(i => i.DashboardId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
