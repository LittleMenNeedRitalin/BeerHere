using BeerHere.Domain.Fun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class SprayDuelConfiguration : IEntityTypeConfiguration<SprayDuel>
{
    public void Configure(EntityTypeBuilder<SprayDuel> b)
    {
        b.ToTable("SprayDuels");
        b.HasKey(d => d.Id);
        b.Property(d => d.Id).ValueGeneratedNever();
        b.Property(d => d.ChallengerWeapon).HasMaxLength(120).IsRequired();
        b.Property(d => d.OpponentWeapon).HasMaxLength(120);
        b.Property(d => d.ChallengerHits).HasMaxLength(1200);
        b.Property(d => d.OpponentHits).HasMaxLength(1200);
        b.HasIndex(d => d.ChallengerId);
        b.HasIndex(d => d.OpponentId);
    }
}
