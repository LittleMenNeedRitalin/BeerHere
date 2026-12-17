using BeerHere.Domain.Lingo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class LingoProgressConfiguration : IEntityTypeConfiguration<LingoProgress>
{
    public void Configure(EntityTypeBuilder<LingoProgress> b)
    {
        b.ToTable("LingoProgress");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.NotesJson).HasMaxLength(4000).IsRequired();
        b.HasIndex(p => new { p.UserId, p.Date, p.Kind, p.Level }).IsUnique();
    }
}
