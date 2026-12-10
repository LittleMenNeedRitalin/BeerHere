using BeerHere.Domain.Shorts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class ShortConfiguration : IEntityTypeConfiguration<Short>
{
    public void Configure(EntityTypeBuilder<Short> b)
    {
        b.ToTable("Shorts");
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.Extension).HasMaxLength(8).IsRequired();
        b.Property(s => s.Caption).HasMaxLength(Short.CaptionMaxLength).IsRequired();
        b.Property(s => s.BarName).HasMaxLength(Short.BarNameMaxLength);
        b.HasIndex(s => s.AuthorId);
    }
}

internal sealed class ShortLikeConfiguration : IEntityTypeConfiguration<ShortLike>
{
    public void Configure(EntityTypeBuilder<ShortLike> b)
    {
        b.ToTable("ShortLikes");
        b.HasKey(l => new { l.ShortId, l.UserId });
    }
}
