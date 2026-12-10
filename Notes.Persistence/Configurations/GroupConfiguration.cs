using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class GroupConfiguration : IEntityTypeConfiguration<GroupDbo>
{
    public void Configure(EntityTypeBuilder<GroupDbo> builder)
    {
        builder.HasIndex(g => new
        {
            g.UserId,
            g.Revision
        });

        builder.HasOne(g => g.User)
               .WithMany(u => u.Groups)
               .HasForeignKey(g => g.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}