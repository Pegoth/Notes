using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class NoticeConfiguration : IEntityTypeConfiguration<NoticeDbo>
{
    public void Configure(EntityTypeBuilder<NoticeDbo> builder)
    {
        builder.HasOne(n => n.User)
               .WithMany(u => u.Notices)
               .HasForeignKey(n => n.UserId)
               .OnDelete(DeleteBehavior.Cascade);

        // Its buttons need the sharing, so it goes with it
        builder.HasOne(n => n.Share)
               .WithMany()
               .HasForeignKey(n => n.ShareId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}