using BeerHere.Infrastructure.Bars.Cache;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class CachedBarConfiguration : IEntityTypeConfiguration<CachedBar>
{
    public void Configure(EntityTypeBuilder<CachedBar> b)
    {
        b.ToTable("CachedBars");
        b.HasKey(x => x.ExternalId);
        b.Property(x => x.ExternalId).HasMaxLength(60);
        b.Property(x => x.TileKey).HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Address).HasMaxLength(200);
        b.Property(x => x.OpeningHours).HasMaxLength(200);
        b.Property(x => x.Website).HasMaxLength(300);
        b.Property(x => x.ImageUrl).HasMaxLength(500);
        b.Property(x => x.ImageSourceUrl).HasMaxLength(500);
        b.HasIndex(x => x.TileKey);
        b.HasIndex(x => new { x.Latitude, x.Longitude });
    }
}

internal sealed class CachedBarTileConfiguration : IEntityTypeConfiguration<CachedBarTile>
{
    public void Configure(EntityTypeBuilder<CachedBarTile> b)
    {
        b.ToTable("CachedBarTiles");
        b.HasKey(x => x.TileKey);
        b.Property(x => x.TileKey).HasMaxLength(30);
    }
}
