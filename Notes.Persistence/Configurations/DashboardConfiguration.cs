using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class DashboardConfiguration : IEntityTypeConfiguration<DashboardDbo>
{
    public void Configure(EntityTypeBuilder<DashboardDbo> builder)
    {
        builder.HasIndex(d => new
        {
            d.UserId,
            d.Revision
        });

        builder.HasOne(d => d.User)
               .WithMany(u => u.Dashboards)
               .HasForeignKey(d => d.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
