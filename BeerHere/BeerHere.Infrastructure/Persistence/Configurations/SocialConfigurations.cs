using BeerHere.Domain.Social;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class StampReactionConfiguration : IEntityTypeConfiguration<StampReaction>
{
    public void Configure(EntityTypeBuilder<StampReaction> b)
    {
        b.ToTable("StampReactions");
        b.HasKey(r => new { r.StampId, r.UserId });
        b.Property(r => r.Emoji).HasMaxLength(StampReaction.EmojiMaxLength).IsRequired();
    }
}

internal sealed class PingArrivalConfiguration : IEntityTypeConfiguration<PingArrival>
{
    public void Configure(EntityTypeBuilder<PingArrival> b)
    {
        b.ToTable("PingArrivals");
        b.HasKey(a => new { a.PingId, a.UserId });
        b.Property(a => a.Kind).HasConversion<string>().HasMaxLength(12);
    }
}

internal sealed class FriendGroupConfiguration : IEntityTypeConfiguration<FriendGroup>
{
    public void Configure(EntityTypeBuilder<FriendGroup> b)
    {
        b.ToTable("FriendGroups");
        b.HasKey(g => g.Id);
        b.Property(g => g.Id).ValueGeneratedNever();
        b.Property(g => g.Name).HasMaxLength(FriendGroup.NameMaxLength).IsRequired();
        b.HasMany(g => g.Members).WithOne().HasForeignKey("GroupId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(g => g.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(g => g.DomainEvents);
        b.HasIndex(g => g.OwnerId);
    }
}

internal sealed class FriendGroupMemberConfiguration : IEntityTypeConfiguration<FriendGroupMember>
{
    public void Configure(EntityTypeBuilder<FriendGroupMember> b)
    {
        b.ToTable("FriendGroupMembers");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.HasIndex("GroupId", nameof(FriendGroupMember.UserId)).IsUnique();
    }
}
