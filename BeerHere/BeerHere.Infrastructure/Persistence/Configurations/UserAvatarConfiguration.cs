using BeerHere.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class UserAvatarConfiguration : IEntityTypeConfiguration<UserAvatar>
{
    public void Configure(EntityTypeBuilder<UserAvatar> b)
    {
        b.ToTable("UserAvatars");
        b.HasKey(a => a.UserId);
        b.Property(a => a.UserId).ValueGeneratedNever();
        b.Property(a => a.Data).IsRequired();
        b.Property(a => a.ContentType).HasMaxLength(20).IsRequired();
    }
}
