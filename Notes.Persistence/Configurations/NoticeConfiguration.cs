using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notes.Persistence.Converters;
using Notes.Persistence.Models;

namespace Notes.Persistence.Configurations;

public class NoticeConfiguration : IEntityTypeConfiguration<NoticeDbo>
{
    public void Configure(EntityTypeBuilder<NoticeDbo> builder)
    {
        // Counted ids would tell the sender of an invitation whether it arrived: their own notices before and after it would have a gap between them
        builder.Property(n => n.Id)
               .HasValueGenerator<RandomIdGenerator>();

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