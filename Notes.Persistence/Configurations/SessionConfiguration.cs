using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class SessionConfiguration : IEntityTypeConfiguration<SessionDbo>
{
    public void Configure(EntityTypeBuilder<SessionDbo> builder)
    {
        builder.HasIndex(s => s.TokenHash).IsUnique();
        builder.HasIndex(s => s.ExpiresAt);

        builder.HasOne(s => s.User)
               .WithMany(u => u.Sessions)
               .HasForeignKey(s => s.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.ParentSession)
               .WithMany(s => s.ChildSessions)
               .HasForeignKey(s => s.ParentSessionId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}