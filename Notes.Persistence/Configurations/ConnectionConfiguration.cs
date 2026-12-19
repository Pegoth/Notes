using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class ConnectionConfiguration : IEntityTypeConfiguration<ConnectionDbo>
{
    public void Configure(EntityTypeBuilder<ConnectionDbo> builder)
    {
        builder.HasIndex(c => c.AuthorizationId);

        builder.HasOne(c => c.Session)
               .WithOne(s => s.Connection)
               .HasForeignKey<ConnectionDbo>(c => c.SessionId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
