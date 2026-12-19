using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class ConnectionGroupConfiguration : IEntityTypeConfiguration<ConnectionGroupDbo>
{
    public void Configure(EntityTypeBuilder<ConnectionGroupDbo> builder)
    {
        builder.HasKey(g => new
        {
            g.SessionId,
            g.GroupId
        });

        builder.HasOne(g => g.Connection)
               .WithMany(c => c.Groups)
               .HasForeignKey(g => g.SessionId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
