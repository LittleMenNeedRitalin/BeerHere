using BeerHere.Domain.Bars;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class BarProfileConfiguration : IEntityTypeConfiguration<BarProfile>
{
    public void Configure(EntityTypeBuilder<BarProfile> b)
    {
        b.ToTable("BarProfiles");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.BarId).HasMaxLength(100).IsRequired();
        b.Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Property(p => p.Address).HasMaxLength(200);
        b.Property(p => p.Phone).HasMaxLength(40);
        b.Property(p => p.Email).HasMaxLength(120);
        b.Property(p => p.Website).HasMaxLength(300);
        b.Property(p => p.Instagram).HasMaxLength(300);
        b.Property(p => p.OpeningHours).HasMaxLength(300);
        b.HasIndex(p => p.BarId).IsUnique();
    }
}
