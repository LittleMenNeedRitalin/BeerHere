using BeerHere.Domain.Hitster;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class HitsterTableConfiguration : IEntityTypeConfiguration<HitsterTable>
{
    public void Configure(EntityTypeBuilder<HitsterTable> b)
    {
        b.ToTable("HitsterTables");
        b.HasKey(t => t.Id);
        b.Property(t => t.Id).ValueGeneratedNever();
        b.Property(t => t.InvitedIds).HasMaxLength(400).IsRequired();
        b.Property(t => t.JoinedIds).HasMaxLength(400).IsRequired();
        b.Ignore(t => t.Invited);
        b.Ignore(t => t.Joined);
        b.HasIndex(t => t.HostId);
    }
}

internal sealed class HitsterTrackConfiguration : IEntityTypeConfiguration<HitsterTrack>
{
    public void Configure(EntityTypeBuilder<HitsterTrack> b)
    {
        b.ToTable("HitsterTracks");
        b.HasKey(t => t.Key);
        b.Property(t => t.Key).HasMaxLength(200);
        b.Property(t => t.SpotifyId).HasMaxLength(30);
        b.Property(t => t.Artist).HasMaxLength(100).IsRequired();
        b.Property(t => t.Title).HasMaxLength(120).IsRequired();
    }
}
