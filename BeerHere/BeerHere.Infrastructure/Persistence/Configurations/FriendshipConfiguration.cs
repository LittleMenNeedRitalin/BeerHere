using BeerHere.Domain.Friendships;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class FriendshipConfiguration : IEntityTypeConfiguration<Friendship>
{
    public void Configure(EntityTypeBuilder<Friendship> b)
    {
        b.ToTable("Friendships");
        b.HasKey(f => f.Id);
        b.Property(f => f.Id).ValueGeneratedNever();
        b.Property(f => f.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(f => f.DomainEvents);
        b.HasIndex(f => f.RequesterId);
        b.HasIndex(f => f.AddresseeId);
    }
}
