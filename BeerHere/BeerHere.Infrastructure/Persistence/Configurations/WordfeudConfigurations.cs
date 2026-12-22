using BeerHere.Domain.Wordfeud;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class WordfeudMatchConfiguration : IEntityTypeConfiguration<WordfeudMatch>
{
    public void Configure(EntityTypeBuilder<WordfeudMatch> b)
    {
        b.ToTable("WordfeudMatches");
        b.HasKey(m => m.Id);
        b.Property(m => m.Id).ValueGeneratedNever();
        b.Property(m => m.GameJson).IsRequired();
        b.HasIndex(m => m.PlayerA);
        b.HasIndex(m => m.PlayerB);
    }
}
