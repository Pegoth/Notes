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
    }
}