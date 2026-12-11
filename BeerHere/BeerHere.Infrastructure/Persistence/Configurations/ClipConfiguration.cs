using BeerHere.Domain.Clips;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class ClipConfiguration : IEntityTypeConfiguration<Clip>
{
    public void Configure(EntityTypeBuilder<Clip> b)
    {
        b.ToTable("Clips");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).ValueGeneratedNever();
        b.Property(c => c.Provider).HasMaxLength(20).IsRequired();
        b.Property(c => c.ExternalId).HasMaxLength(20).IsRequired();
        b.Property(c => c.Title).HasMaxLength(Clip.TitleMaxLength).IsRequired();
        b.HasIndex(c => new { c.Provider, c.ExternalId }).IsUnique();
        b.HasIndex(c => c.Status);
    }
}

internal sealed class ClipCheerConfiguration : IEntityTypeConfiguration<ClipCheer>
{
    public void Configure(EntityTypeBuilder<ClipCheer> b) { b.ToTable("ClipCheers"); b.HasKey(c => new { c.ClipId, c.UserId }); }
}

internal sealed class ClipReportConfiguration : IEntityTypeConfiguration<ClipReport>
{
    public void Configure(EntityTypeBuilder<ClipReport> b) { b.ToTable("ClipReports"); b.HasKey(c => new { c.ClipId, c.UserId }); }
}
