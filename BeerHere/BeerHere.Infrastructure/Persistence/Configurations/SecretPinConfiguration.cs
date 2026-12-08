using BeerHere.Domain.Fun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BeerHere.Infrastructure.Persistence.Configurations;

internal sealed class SecretPinConfiguration : IEntityTypeConfiguration<SecretPin>
{
    public void Configure(EntityTypeBuilder<SecretPin> b)
    {
        b.ToTable("SecretPins");
        b.HasKey(p => p.Id);
        b.Property(p => p.Id).ValueGeneratedNever();
        b.Property(p => p.Title).HasMaxLength(SecretPin.TitleMaxLength).IsRequired();
        b.Property(p => p.Note).HasMaxLength(SecretPin.NoteMaxLength).IsRequired();
        b.HasIndex(p => p.CreatedBy);
    }
}
